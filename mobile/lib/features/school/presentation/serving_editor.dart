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
    this.creation,
    this.current,
    this.currentSettlementId,
    this.currentSnapshotToken,
  });

  final SchoolController controller;
  final String title;
  final String date;
  final List<ServingDishDraft> dishes;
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
  bool busy = false;
  ServingFields? lastPayload;
  String? requestId;

  @override
  void dispose() {
    reason.dispose();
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
    final entered = dishes
        .where((dish) => (dish.fields['servedPortions'] as int) > 0)
        .toList();
    if (entered.isEmpty ||
        (widget.current != null && reason.text.trim().isEmpty)) {
      workflowNotice(
        context,
        widget.current == null
            ? 'Nhập số suất phục vụ của ít nhất một món.'
            : 'Nhập lý do điều chỉnh và ít nhất một món đã phục vụ.',
      );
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
      final result = await widget.controller.execute(
        widget.current == null
            ? SchoolOperation.createServing
            : SchoolOperation.correctServing,
        context: {'id': widget.current?.text('id')},
        input: payload,
      );
      if (mounted) Navigator.of(context).pop(result.summary);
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
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          MealSectionTitle(widget.title),
          for (final (index, dish) in dishes.indexed)
            WorkflowCard(
              title: dish.label,
              subtitle: (dish.fields['servedPortions'] as int) > 0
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
          FilledButton(
            onPressed: busy ? null : save,
            child: Text(busy ? 'Đang lưu…' : 'Lưu bản phục vụ'),
          ),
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
    text: original.number('servedPortions') > 0
        ? original.text('servedPortions')
        : '',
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
    final count = int.tryParse(portions.text.trim());
    if (count == null ||
        count <= 0 ||
        count > 2147483647 ||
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
