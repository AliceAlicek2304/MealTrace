import 'package:flutter/material.dart';
import 'package:uuid/uuid.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/school_models.dart';
import '../domain/serving_draft.dart';
import 'kitchen_workflow_widgets.dart';
import 'school_controller.dart';
import 'serving_ingredient_editor.dart';

class ServingEditor extends StatefulWidget {
  const ServingEditor({
    super.key,
    required this.controller,
    required this.title,
    required this.date,
    required this.dishes,
    required this.settledCount,
    this.creation,
    this.current,
    this.currentSettlementId,
    this.currentSnapshotToken,
  });

  final SchoolController controller;
  final String title;
  final String date;
  final List<ServingDishDraft> dishes;
  final int settledCount;
  final ServingFields? creation;
  final SchoolRecord? current;
  final String? currentSettlementId;
  final String? currentSnapshotToken;

  @override
  State<ServingEditor> createState() => _ServingEditorState();
}

class _ServingEditorState extends State<ServingEditor> {
  late final dishes = [...widget.dishes];
  final reason = TextEditingController();
  late final cooked = TextEditingController(
    text: widget.current?.text('cookedPortions') ?? '',
  );
  late final served = TextEditingController(
    text: widget.current?.text('mealServedPortions') ?? '',
  );
  late final variance = TextEditingController(
    text: widget.current?.text('varianceReason'),
  );
  bool busy = false;
  ServingFields? lastPayload;
  String? requestId;

  @override
  void dispose() {
    reason.dispose();
    cooked.dispose();
    served.dispose();
    variance.dispose();
    super.dispose();
  }

  Future<void> editDish(int index) async {
    final edited = await openWorkflow<ServingDishDraft>(
      context,
      _ServingDishEditor(widget.controller, widget.date, dishes[index]),
    );
    if (mounted && edited != null) setState(() => dishes[index] = edited);
  }

  Future<void> save() async {
    if (busy) return;
    final cookedCount = portionInput(cooked.text);
    final servedCount = portionInput(served.text, allowZero: true);
    final entered = dishes
        .where((dish) => dish.fields['servedPortions'] != null)
        .toList();
    if (cookedCount == null || servedCount == null) {
      workflowNotice(
        context,
        'Nhập số suất nấu lớn hơn 0 và số suất phục vụ toàn bữa từ 0 trở lên.',
      );
      return;
    }
    if (entered.isEmpty) {
      workflowNotice(
        context,
        'Mở ít nhất một món và nhập số suất thực phục vụ, kể cả 0.',
      );
      return;
    }
    if (servedCount == 0 &&
        entered.any((dish) => dish.fields['servedPortions'] != 0)) {
      workflowNotice(
        context,
        'Khi cả bữa phục vụ 0 suất, mỗi món đã nhập phải có 0 suất.',
      );
      return;
    }
    if (variance.text.trim().isEmpty &&
        (cookedCount != widget.settledCount ||
            servedCount != cookedCount ||
            entered.any((dish) => dish.fields['servedPortions'] == 0))) {
      workflowNotice(
        context,
        'Nhập lý do chênh lệch số suất hoặc lý do có món phục vụ 0 suất.',
      );
      return;
    }
    if (widget.current != null && reason.text.trim().isEmpty) {
      workflowNotice(context, 'Nhập lý do điều chỉnh bản phục vụ.');
      return;
    }
    if (widget.current != null &&
        (widget.currentSettlementId?.isNotEmpty != true ||
            widget.currentSnapshotToken?.isNotEmpty != true)) {
      workflowNotice(
        context,
        'Chưa tải được bản chốt suất mới nhất. Tải lại phiên ăn rồi thử lại.',
      );
      return;
    }
    final payload = <String, Object?>{
      ...?widget.creation,
      'cookedPortions': cookedCount,
      'mealServedPortions': servedCount,
      'varianceReason': variance.text.trim().isEmpty
          ? null
          : variance.text.trim(),
      if (widget.current case final current?) ...{
        'expectedVersion': current.number('version'),
        'reason': reason.text.trim(),
        'settlementId': widget.currentSettlementId,
        'snapshotToken': widget.currentSnapshotToken,
      },
      'dishes': entered
          .map((dish) => _dishPayload(SchoolRecord(dish.fields)))
          .toList(),
    };
    if (widget.current == null) {
      if (!sameServingInput(payload, lastPayload)) {
        requestId = const Uuid().v4();
        lastPayload = Map.unmodifiable(payload);
      }
      payload['clientRequestId'] = requestId;
    }
    setState(() => busy = true);
    try {
      final result = widget.current != null
          ? await widget.controller.execute(
              SchoolOperation.correctServing,
              context: {'id': widget.current!.text('id')},
              input: payload,
            )
          : await submitKitchenAction(
              context,
              scope: widget.title,
              action: 'lưu phục vụ',
              submit: (confirm) => widget.controller.execute(
                SchoolOperation.createServing,
                input: {...payload, 'confirmClosePendingAmendments': confirm},
              ),
            );
      if (mounted && result != null) Navigator.of(context).pop(result.summary);
    } on SchoolFailure catch (error) {
      if (mounted) workflowError(context, error);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  ServingFields _dishPayload(SchoolRecord dish) => {
    'plannedRecipeVersionId': dish.text('plannedRecipeVersionId'),
    'actualRecipeVersionId': dish.text('actualRecipeVersionId'),
    'servedPortions': dish.number('servedPortions'),
    if (dish['dishCookedPortions'] != null)
      'dishCookedPortions': dish.number('dishCookedPortions'),
    'substitutionReason': dish.text('substitutionReason').isEmpty
        ? null
        : dish.text('substitutionReason'),
    'ingredients': [
      for (final item in dish.records('ingredients'))
        {
          ...servingFields(item)..remove('ingredientName'),
          'allocations': [
            for (final allocation in item.records('allocations'))
              servingFields(allocation)..remove('sourceLabel'),
          ],
        },
    ],
  };

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(
        widget.current == null ? 'Ghi nhận phục vụ' : 'Điều chỉnh phục vụ',
      ),
    ),
    bottomNavigationBar: Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SafeArea(
        top: false,
        minimum: const EdgeInsets.all(12),
        child: FilledButton(
          onPressed: busy ? null : save,
          child: Text(busy ? 'Đang lưu…' : 'Lưu bản phục vụ'),
        ),
      ),
    ),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          MealSectionTitle(widget.title),
          Text(
            'Đã chốt ${widget.settledCount} suất. Nhập số thực tế của cả bữa, không cộng số suất các món.',
          ),
          const SizedBox(height: 12),
          TextField(
            controller: cooked,
            enabled: !busy,
            keyboardType: TextInputType.number,
            decoration: const InputDecoration(labelText: 'Số suất đã nấu'),
          ),
          const SizedBox(height: 12),
          TextField(
            controller: served,
            enabled: !busy,
            keyboardType: TextInputType.number,
            decoration: const InputDecoration(
              labelText: 'Số suất phục vụ toàn bữa',
            ),
          ),
          const SizedBox(height: 12),
          TextField(
            controller: variance,
            enabled: !busy,
            maxLength: 500,
            decoration: const InputDecoration(
              labelText: 'Lý do chênh lệch',
              helperText: 'Khi số suất khác nhau hoặc có món phục vụ 0 suất',
              helperMaxLines: 2,
            ),
          ),
          const MealSectionTitle(
            'Món thực tế',
            subtitle:
                'Chỉ lưu các món đã nhập số suất. Nhập 0 nếu đã nấu nhưng không phục vụ.',
          ),
          for (final (index, dish) in dishes.indexed)
            WorkflowCard(
              title: dish.label,
              subtitle: dish.fields['servedPortions'] != null
                  ? '${dish.fields['servedPortions']} suất'
                  : 'Chưa nhập số suất',
              onTap: busy ? null : () => editDish(index),
            ),
          if (widget.current != null)
            TextField(
              controller: reason,
              enabled: !busy,
              maxLength: 500,
              decoration: const InputDecoration(labelText: 'Lý do điều chỉnh'),
            ),
          const SizedBox(height: 16),
        ],
      ),
    ),
  );
}

class _ServingDishEditor extends StatefulWidget {
  const _ServingDishEditor(this.controller, this.date, this.dish);
  final SchoolController controller;
  final String date;
  final ServingDishDraft dish;

  @override
  State<_ServingDishEditor> createState() => _ServingDishEditorState();
}

class _ServingDishEditorState extends State<_ServingDishEditor> {
  late final original = SchoolRecord(widget.dish.fields);
  late String actualId = original.text('actualRecipeVersionId');
  late String actualName = original.text('actualName');
  late final portions = TextEditingController(
    text: original.text('servedPortions'),
  );
  late final dishCooked = TextEditingController(
    text: original.text('dishCookedPortions'),
  );
  late final reason = TextEditingController(
    text: original.text('substitutionReason'),
  );
  late final ingredients = [...original.records('ingredients')];
  String get plannedId => original.text('plannedRecipeVersionId');
  bool get substituted => actualId != plannedId;

  @override
  void dispose() {
    portions.dispose();
    dishCooked.dispose();
    reason.dispose();
    super.dispose();
  }

  Future<void> selectRecipe() async {
    final recipe = await openWorkflow<SchoolRecord>(
      context,
      WorkflowChooser(
        controller: widget.controller,
        operation: SchoolOperation.recipeCatalog,
        title: 'Chọn món thay thế',
        searchable: true,
        label: (item) => item.title,
        subtitle: (item) => 'Phiên bản ${item.number('version')}',
      ),
    );
    if (!mounted ||
        recipe == null ||
        recipe.text('versionId').isEmpty ||
        recipe.text('versionId') == actualId) {
      return;
    }
    if (ingredients.isNotEmpty && !await _confirmClear()) return;
    if (!mounted) return;
    setState(() {
      actualId = recipe.text('versionId');
      actualName = recipe.title;
      ingredients.clear();
    });
  }

  Future<bool> _confirmClear() async =>
      await showDialog<bool>(
        context: context,
        builder: (dialog) => AlertDialog(
          title: const Text('Đổi món đã nhập?'),
          content: const Text(
            'Bạn sẽ cần nhập lại nguyên liệu thực dùng cho món mới.',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(dialog, false),
              child: const Text('Quay lại'),
            ),
            FilledButton(
              onPressed: () => Navigator.pop(dialog, true),
              child: const Text('Đổi món'),
            ),
          ],
        ),
      ) ==
      true;

  Future<void> editIngredient([int? index]) async {
    final entry = await openWorkflow<SchoolRecord>(
      context,
      ServingIngredientEditor(
        controller: widget.controller,
        date: widget.date,
        initial: index == null ? null : ingredients[index],
      ),
    );
    if (!mounted || entry == null) return;
    if (ingredients.indexed.any(
      (row) =>
          row.$1 != index &&
          row.$2.text('ingredientId') == entry.text('ingredientId'),
    )) {
      workflowNotice(context, 'Nguyên liệu này đã có. Hãy sửa dòng đã nhập.');
      return;
    }
    setState(() {
      if (index == null) {
        ingredients.add(entry);
      } else {
        ingredients[index] = entry;
      }
    });
  }

  void save() {
    final count = portionInput(portions.text, allowZero: true);
    final dishCount = portionInput(dishCooked.text);
    if (count == null ||
        (dishCooked.text.trim().isNotEmpty && dishCount == null) ||
        (substituted && reason.text.trim().isEmpty)) {
      workflowNotice(context, 'Nhập số suất hợp lệ và lý do nếu có đổi món.');
      return;
    }
    Navigator.of(context).pop(
      ServingDishDraft(widget.dish.label, {
        'plannedRecipeVersionId': plannedId,
        'actualRecipeVersionId': actualId,
        'actualName': actualName,
        'servedPortions': count,
        'dishCookedPortions': ?dishCount,
        if (substituted) 'substitutionReason': reason.text.trim(),
        'ingredients': ingredients,
      }),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Món phục vụ')),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          MealSectionTitle(widget.dish.label),
          TextField(
            controller: portions,
            keyboardType: TextInputType.number,
            decoration: const InputDecoration(
              labelText: 'Số suất thực phục vụ',
            ),
          ),
          const SizedBox(height: 12),
          TextField(
            controller: dishCooked,
            keyboardType: TextInputType.number,
            decoration: const InputDecoration(
              labelText: 'Suất nấu của món (tùy chọn)',
            ),
          ),
          const SizedBox(height: 12),
          WorkflowCard(
            title: substituted
                ? (actualName.isEmpty ? 'Món thay thế đã ghi' : actualName)
                : 'Theo thực đơn',
            subtitle: 'Món thực phục vụ',
            onTap: selectRecipe,
          ),
          if (substituted) ...[
            TextButton(
              onPressed: () async {
                if (ingredients.isNotEmpty && !await _confirmClear()) return;
                if (!mounted) return;
                setState(() {
                  actualId = plannedId;
                  actualName = '';
                  ingredients.clear();
                });
              },
              child: const Text('Dùng món theo thực đơn'),
            ),
            TextField(
              controller: reason,
              maxLength: 500,
              decoration: const InputDecoration(labelText: 'Lý do đổi món'),
            ),
          ],
          const SizedBox(height: 16),
          const MealSectionTitle('Nguyên liệu thực dùng'),
          for (final (index, item) in ingredients.indexed)
            Row(
              children: [
                Expanded(
                  child: WorkflowCard(
                    title: item.text('ingredientName').isEmpty
                        ? 'Nguyên liệu ${index + 1}'
                        : item.text('ingredientName'),
                    subtitle:
                        '${item.text('quantity')} ${item.text('unit')}${item.record('sourceGap') == null ? '' : ' · Thiếu nguồn'}',
                    onTap: () => editIngredient(index),
                  ),
                ),
                IconButton(
                  tooltip: 'Bỏ nguyên liệu ${index + 1}',
                  icon: const Icon(Icons.close),
                  onPressed: () => setState(() => ingredients.removeAt(index)),
                ),
              ],
            ),
          OutlinedButton.icon(
            onPressed: editIngredient,
            icon: const Icon(Icons.add),
            label: const Text('Thêm nguyên liệu'),
          ),
          const SizedBox(height: 12),
          FilledButton(onPressed: save, child: const Text('Lưu món')),
        ],
      ),
    ),
  );
}
