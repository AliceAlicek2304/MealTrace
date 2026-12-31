import 'package:flutter/material.dart';
import 'package:uuid/uuid.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/school_models.dart';
import '../domain/serving_draft.dart';
import 'kitchen_workflow_widgets.dart';
import 'school_controller.dart';
import 'preparation_review.dart';
import 'kitchen_conflict.dart';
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
    this.onReload,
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
  final Future<void> Function(SchoolRecord day)? onReload;

  @override
  State<ServingEditor> createState() => _ServingEditorState();
}

class _ServingEditorState extends State<ServingEditor> {
  bool get prepared => widget.creation?['preparationRevision'] != null;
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
  String? conflict;
  bool dirty = false;

  void markDirty() {
    if (!dirty && mounted) setState(() => dirty = true);
  }

  Future<void> reload() async {
    if (busy) return;
    setState(() => busy = true);
    try {
      if (dirty && !await confirmDiscard(context, reload: true)) return;
      if (!mounted) return;
      final dayId =
          widget.current?.text('mealDayId') ??
          widget.creation?['mealDayId'] as String?;
      if (dayId == null || widget.onReload == null) {
        throw const SchoolFailure('Mở lại lớp để đối chiếu bản mới.');
      }
      final day = await reviewedDay(context, widget.controller, dayId);
      if (!mounted) return;
      await widget.onReload!(day);
      if (mounted) Navigator.pop(context);
    } on SchoolFailure catch (error) {
      if (mounted) workflowError(context, error);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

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

  String servingName(ServingDishDraft dish) {
    final actual = dish.fields['actualName'];
    if (dish.fields['plannedRecipeVersionId'] !=
            dish.fields['actualRecipeVersionId'] &&
        actual is String &&
        actual.trim().isNotEmpty) {
      return actual;
    }
    return dish.label;
  }

  Future<void> editDish(int index) async {
    FocusManager.instance.primaryFocus?.unfocus();
    final edited = await openWorkflow<ServingDishDraft>(
      context,
      ServingDishEditor(
        widget.controller,
        widget.date,
        dishes[index],
        prepared: prepared,
      ),
    );
    if (mounted && edited != null) {
      setState(() {
        dishes[index] = edited;
        dirty = true;
      });
    }
  }

  Future<void> save() async {
    if (busy || conflict != null) return;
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
    if (prepared && entered.length != dishes.length) {
      workflowNotice(
        context,
        'Nhập số suất cho từng món đã chế biến, kể cả 0.',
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
          .map(
            (dish) => prepared
                ? {
                    'plannedRecipeVersionId':
                        dish.fields['plannedRecipeVersionId'],
                    'actualRecipeVersionId':
                        dish.fields['actualRecipeVersionId'],
                    'servedPortions': dish.fields['servedPortions'],
                    'ingredients': <Object?>[],
                  }
                : dishPayload(SchoolRecord(dish.fields)),
          )
          .toList(),
    };
    if (widget.current == null) {
      if (!sameServingInput(payload, lastPayload)) {
        requestId = const Uuid().v4();
        lastPayload = Map.unmodifiable(payload);
      }
      payload['clientRequestId'] = requestId;
    }
    FocusManager.instance.primaryFocus?.unfocus();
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
              review: PreparationReview(
                widget.controller,
                widget.creation?['mealDayId'] as String? ?? '',
                widget.creation?['classId'] as String? ?? '',
                widget.creation?['snapshotToken'] as String? ?? '',
              ),
              scope: widget.title,
              action: 'lưu phục vụ',
              submit: (reviewedIds) => widget.controller.execute(
                SchoolOperation.createServing,
                input: {
                  ...payload,
                  'confirmClosePendingAmendments': reviewedIds != null,
                  'expectedPendingAmendmentIds': ?reviewedIds,
                },
              ),
            );
      if (mounted && result != null) Navigator.of(context).pop(result.summary);
    } on SchoolFailure catch (error) {
      if (!mounted) return;
      conflict = kitchenConflict(error);
      if (conflict == null) workflowError(context, error);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope<SchoolRecord>(
    canPop: !busy && !dirty,
    onPopInvokedWithResult: (didPop, _) async {
      if (didPop || busy || !dirty) return;
      if (await confirmDiscard(context) && context.mounted) {
        Navigator.pop(context);
      }
    },
    child: Scaffold(
      appBar: AppBar(
        title: Text(
          widget.current == null ? 'Ghi nhận phục vụ' : 'Điều chỉnh phục vụ',
        ),
      ),
      bottomNavigationBar: conflict != null
          ? KitchenConflictBar(conflict!, busy ? null : reload)
          : Padding(
              padding: EdgeInsets.only(
                bottom: MediaQuery.viewInsetsOf(context).bottom,
              ),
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
              onChanged: (_) => markDirty(),
              keyboardType: TextInputType.number,
              decoration: const InputDecoration(labelText: 'Số suất đã nấu'),
            ),
            const SizedBox(height: 12),
            TextField(
              controller: served,
              enabled: !busy,
              onChanged: (_) => markDirty(),
              keyboardType: TextInputType.number,
              decoration: const InputDecoration(
                labelText: 'Số suất phục vụ toàn bữa',
              ),
            ),
            const SizedBox(height: 12),
            TextField(
              controller: variance,
              enabled: !busy,
              onChanged: (_) => markDirty(),
              maxLength: 500,
              decoration: const InputDecoration(
                labelText: 'Lý do chênh lệch',
                helperText: 'Khi số suất khác nhau hoặc có món phục vụ 0 suất',
                helperMaxLines: 2,
              ),
            ),
            MealSectionTitle(
              'Món thực tế',
              subtitle: prepared
                  ? 'Nguồn đã lưu ở bước chế biến. Nhập số suất của từng món, kể cả 0.'
                  : 'Chỉ lưu các món đã nhập số suất. Nhập 0 nếu đã nấu nhưng không phục vụ.',
            ),
            for (final (index, dish) in dishes.indexed)
              WorkflowCard(
                title: servingName(dish),
                subtitle: dish.fields['servedPortions'] != null
                    ? '${dish.fields['servedPortions']} suất'
                    : 'Chưa nhập số suất',
                onTap: busy ? null : () => editDish(index),
              ),
            if (widget.current != null)
              TextField(
                controller: reason,
                enabled: !busy,
                onChanged: (_) => markDirty(),
                maxLength: 500,
                decoration: const InputDecoration(
                  labelText: 'Lý do điều chỉnh',
                ),
              ),
            const SizedBox(height: 16),
          ],
        ),
      ),
    ),
  );
}

class ServingDishEditor extends StatefulWidget {
  const ServingDishEditor(
    this.controller,
    this.date,
    this.dish, {
    super.key,
    this.cooking = false,
    this.prepared = false,
    this.settledCount = 0,
  });
  final bool cooking;
  final bool prepared;
  final int settledCount;
  final SchoolController controller;
  final String date;
  final ServingDishDraft dish;

  @override
  State<ServingDishEditor> createState() => _ServingDishEditorState();
}

class _ServingDishEditorState extends State<ServingDishEditor> {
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
    FocusManager.instance.primaryFocus?.unfocus();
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

  bool loadingTemplate = false;

  Future<void> chooseFromTemplate() async {
    FocusManager.instance.primaryFocus?.unfocus();
    final recipe = actualId;
    setState(() => loadingTemplate = true);
    try {
      final result = await widget.controller.execute(
        SchoolOperation.cookingIngredients,
        input: {'recipeVersionId': recipe},
      );
      if (!mounted || actualId != recipe) return;
      final options = result.records
          .where(
            (line) => !ingredients.any(
              (i) => i.text('ingredientId') == line.text('ingredientId'),
            ),
          )
          .toList();
      if (options.isEmpty) {
        workflowNotice(
          context,
          'Không còn nguyên liệu mới trong công thức. Có thể thêm thủ công.',
        );
        return;
      }
      final count = portionInput(dishCooked.text) ?? widget.settledCount;
      final selected = await showModalBottomSheet<SchoolRecord>(
        context: context,
        useSafeArea: true,
        builder: (sheet) => SafeArea(
          child: ListView(
            shrinkWrap: true,
            children: [
              ListTile(
                title: const Text('Chọn nguyên liệu'),
                subtitle: Text(
                  'Định lượng gợi ý cho $count suất. Kiểm tra lại lượng thực dùng.',
                ),
              ),
              for (final line in options)
                ListTile(
                  title: Text(line.text('ingredientName')),
                  subtitle: Text(
                    "${line.text('quantityPerPortion')} ${line.text('unit')} mỗi suất",
                  ),
                  onTap: () => Navigator.pop(sheet, line),
                ),
            ],
          ),
        ),
      );
      if (!mounted || selected == null) return;
      final unit = selected.text('unit').toLowerCase();
      final amount =
          (selected['quantityPerPortion'] as num) *
          count *
          (unit == 'kg' || unit == 'l' ? 1000 : 1);
      await editIngredient(
        null,
        SchoolRecord({
          ...selected.fields,
          'unit': servingUnitGroup(unit),
          'quantity': double.parse(amount.toStringAsFixed(6)),
        }),
      );
    } on SchoolFailure catch (error) {
      if (mounted) workflowError(context, error);
    } finally {
      if (mounted) setState(() => loadingTemplate = false);
    }
  }

  Future<void> editIngredient([int? index, SchoolRecord? initial]) async {
    FocusManager.instance.primaryFocus?.unfocus();
    final entry = await openWorkflow<SchoolRecord>(
      context,
      ServingIngredientEditor(
        controller: widget.controller,
        date: widget.date,
        initial: index == null ? initial : ingredients[index],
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
    if (widget.prepared) {
      if (count == null) {
        workflowNotice(context, 'Nhập số suất thực phục vụ từ 0 trở lên.');
        return;
      }
      Navigator.pop(
        context,
        ServingDishDraft(widget.dish.label, {
          ...widget.dish.fields,
          'servedPortions': count,
        }),
      );
      return;
    }
    if (widget.cooking && ingredients.isEmpty) {
      workflowNotice(
        context,
        'Thêm nguyên liệu thực dùng và chọn nguồn trước khi lưu món.',
      );
      return;
    }
    if ((!widget.cooking && count == null) ||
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
        if (!widget.cooking) 'servedPortions': count,
        'dishCookedPortions': ?dishCount,
        if (substituted) 'substitutionReason': reason.text.trim(),
        'ingredients': ingredients,
      }),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(widget.cooking ? 'Chế biến món' : 'Món phục vụ'),
    ),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          MealSectionTitle(
            substituted ? 'Dự kiến: ${widget.dish.label}' : widget.dish.label,
          ),
          if (widget.prepared && substituted) ...[
            Text(
              'Thực tế: ${actualName.isEmpty ? "Món thay thế" : actualName}',
            ),
            if (reason.text.isNotEmpty) Text('Lý do đổi món: ${reason.text}'),
            const SizedBox(height: 12),
          ],
          if (!widget.cooking)
            TextField(
              controller: portions,
              keyboardType: TextInputType.number,
              decoration: const InputDecoration(
                labelText: 'Số suất thực phục vụ',
              ),
            ),
          const SizedBox(height: 12),
          if (!widget.prepared) ...[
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
          ],
          const MealSectionTitle('Nguyên liệu thực dùng'),
          if (widget.cooking)
            OutlinedButton.icon(
              onPressed: loadingTemplate ? null : chooseFromTemplate,
              icon: const Icon(Icons.menu_book_outlined),
              label: const Text('Chọn từ công thức'),
            ),
          for (final (index, item) in ingredients.indexed)
            Row(
              children: [
                Expanded(
                  child: WorkflowCard(
                    title: item.text('ingredientName').isEmpty
                        ? 'Nguyên liệu ${index + 1}'
                        : item.text('ingredientName'),
                    subtitle: [
                      "${item.text('quantity')} ${item.text('unit')}",
                      if (item.record('sourceGap') case final gap?)
                        "Thiếu nguồn ${gap.text('missingQuantity')} ${gap.text('unit')} · ${gap.text('reason')}",
                      for (final line in item.records('allocations'))
                        "${line.text('quantity')} ${line.text('unit')} · ${line.text('sourceLabel')}",
                    ].join('\n'),
                    onTap: widget.prepared ? null : () => editIngredient(index),
                  ),
                ),
                if (!widget.prepared)
                  IconButton(
                    tooltip: 'Bỏ nguyên liệu ${index + 1}',
                    icon: const Icon(Icons.close),
                    onPressed: () =>
                        setState(() => ingredients.removeAt(index)),
                  ),
              ],
            ),
          if (!widget.prepared)
            OutlinedButton.icon(
              onPressed: () => editIngredient(),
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
