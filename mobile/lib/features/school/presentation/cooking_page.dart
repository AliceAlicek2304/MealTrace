import 'package:flutter/material.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/school_models.dart';
import '../domain/serving_draft.dart';
import 'kitchen_workflow_widgets.dart';
import 'kitchen_conflict.dart';
import 'cooking_plan.dart';
import 'school_controller.dart';
import 'serving_editor.dart';

class CookingPage extends StatefulWidget {
  const CookingPage({
    super.key,
    required this.controller,
    required this.title,
    required this.date,
    required this.settledCount,
    required this.creation,
    required this.dishes,
  });

  final SchoolController controller;
  final String title;
  final String date;
  final int settledCount;
  final ServingFields creation;
  final List<ServingDishDraft> dishes;

  @override
  State<CookingPage> createState() => _CookingPageState();
}

class _CookingPageState extends State<CookingPage> {
  late List<ServingDishDraft> dishes = [...widget.dishes];
  int revision = 0;
  bool loading = true;
  bool failed = false;
  bool saving = false;
  bool dirty = false;
  bool changedMenu = false;
  String staff = '';

  List<ServingDishDraft> get ready =>
      dishes.where((dish) => dish.fields['ingredients'] != null).toList();

  @override
  void initState() {
    super.initState();
    load();
  }

  late CookingPlan plan = (
    creation: widget.creation,
    settledCount: widget.settledCount,
    dishes: widget.dishes,
  );
  String? conflict;

  Future<void> load() async {
    setState(() {
      loading = true;
      failed = false;
    });
    try {
      await applyPlan(plan);
    } on SchoolFailure catch (error) {
      if (mounted) {
        failed = true;
        workflowError(context, error);
      }
    } finally {
      if (mounted) setState(() => loading = false);
    }
  }

  Future<void> reloadPlan(SchoolRecord day) async {
    final room = day
        .records('classDiffs')
        .where((row) => row.text('classId') == plan.creation['classId'])
        .firstOrNull;
    if (room == null ||
        (!room.flag('isPreparationLocked') &&
            !day.flag('isPreparationLocked'))) {
      throw const SchoolFailure(
        'Kiểm tra lại lớp và khóa chế biến tại Tiếp nhận suất ăn.',
      );
    }
    if (room.flag('hasServing')) {
      throw const SchoolFailure(
        'Lớp đã phục vụ. Quay lại danh sách để mở hồ sơ.',
      );
    }
    final fresh = await loadCookingPlan(widget.controller, day, room);
    await applyPlan(fresh);
  }

  Future<void> reload() async {
    if (saving) return;
    setState(() => saving = true);
    try {
      if (dirty && !await confirmDiscard(context, reload: true)) return;
      if (!mounted) return;
      final day = await reviewedDay(
        context,
        widget.controller,
        plan.creation['mealDayId'] as String,
      );
      if (mounted) await reloadPlan(day);
    } on SchoolFailure catch (error) {
      if (mounted) workflowError(context, error);
    } finally {
      if (mounted) setState(() => saving = false);
    }
  }

  Future<void> applyPlan(CookingPlan fresh) async {
    SchoolRecord? detail;
    try {
      detail = (await widget.controller.execute(
        SchoolOperation.cookingPreparation,
        input: {
          'mealDayId': fresh.creation['mealDayId'],
          'classId': fresh.creation['classId'],
        },
      )).summary;
    } on SchoolFailure catch (error) {
      if (error.status != 404 || revision > 0) rethrow;
    }
    if (!mounted) return;
    final changed =
        detail != null &&
        (detail.text('menuVersionId') != fresh.creation['menuVersionId'] ||
            detail.text('settlementId') != fresh.creation['settlementId']);
    final saved = {
      if (detail != null && !changed)
        for (final row in detail.records('dishes'))
          row.text('plannedRecipeVersionId'): row,
    };
    final restored = [
      for (final dish in fresh.dishes)
        if (saved[dish.fields['plannedRecipeVersionId']] case final row?)
          restoreDish(dish.label, row, detail!)
        else
          dish,
    ];
    setState(() {
      plan = fresh;
      dishes = restored;
      changedMenu = changed;
      revision = detail?.number('revision') ?? 0;
      staff = detail?.text('staffName') ?? '';
      conflict = null;
      dirty = false;
    });
  }

  ServingDishDraft restoreDish(
    String label,
    SchoolRecord row,
    SchoolRecord detail,
  ) {
    final names = detail.record('ingredientNames');
    final sources = detail.record('sourceLabels');
    return ServingDishDraft(label, {
      ...servingFields(row),
      'actualName': detail
          .record('recipeNames')
          ?.text(row.text('actualRecipeVersionId')),
      'ingredients': [
        for (final item in row.records('ingredients'))
          {
            ...servingFields(item),
            'ingredientName': names?.text(item.text('ingredientId')),
            'allocations': [
              for (final line in item.records('allocations'))
                {
                  ...servingFields(line),
                  'sourceLabel': sources?.text(
                    line.text('sourceEntryVersionId'),
                  ),
                },
            ],
          },
      ],
    });
  }

  Future<void> edit(int index) async {
    final result = await openWorkflow<ServingDishDraft>(
      context,
      ServingDishEditor(
        widget.controller,
        widget.date,
        dishes[index],
        cooking: true,
        settledCount: plan.settledCount,
      ),
    );
    if (result != null && mounted) {
      setState(() {
        dishes[index] = result;
        dirty = true;
      });
    }
  }

  Future<void> save() async {
    if (conflict != null || saving || ready.isEmpty || !dirty) return;
    setState(() => saving = true);
    try {
      final result = await widget.controller.execute(
        SchoolOperation.savePreparation,
        input: {
          ...plan.creation,
          'expectedRevision': revision,
          'dishes': [
            for (final dish in ready)
              dishPayload(SchoolRecord(dish.fields), cooking: true),
          ],
        },
      );
      if (!mounted) return;
      setState(() {
        revision = result.summary.number('revision');
        staff = '';
        changedMenu = false;
        dirty = false;
      });
      workflowNotice(
        context,
        'Đã lưu nguồn chế biến. Có thể quay lại ghi phục vụ sau.',
      );
    } on SchoolFailure catch (error) {
      if (!mounted) return;
      conflict = kitchenConflict(error);
      if (conflict == null) workflowError(context, error);
    } finally {
      if (mounted) setState(() => saving = false);
    }
  }

  Future<void> serve() async {
    final prepared = ready;
    if (prepared.length < dishes.length) {
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (dialog) => AlertDialog(
          title: const Text('Còn món chưa chế biến'),
          content: Text(
            'Chỉ ${prepared.length}/${dishes.length} món đã lưu nguồn sẽ được ghi phục vụ. Tiếp tục?',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(dialog, false),
              child: const Text('Quay lại'),
            ),
            FilledButton(
              onPressed: () => Navigator.pop(dialog, true),
              child: const Text('Tiếp tục'),
            ),
          ],
        ),
      );
      if (!mounted || confirmed != true) return;
    }
    final saved = await openWorkflow<SchoolRecord>(
      context,
      ServingEditor(
        controller: widget.controller,
        title: widget.title,
        date: widget.date,
        settledCount: plan.settledCount,
        onReload: reloadPlan,
        creation: {...plan.creation, 'preparationRevision': revision},
        dishes: prepared,
      ),
    );
    if (mounted && saved != null) Navigator.pop(context, saved);
  }

  @override
  Widget build(BuildContext context) => PopScope<SchoolRecord>(
    canPop: !dirty && !saving,
    onPopInvokedWithResult: (didPop, _) async {
      if (didPop || saving || !dirty) return;
      final discard = await showDialog<bool>(
        context: context,
        builder: (dialog) => AlertDialog(
          scrollable: true,
          title: const Text('Bỏ thay đổi chưa lưu?'),
          content: const Text(
            'Các nguyên liệu và phiếu nguồn vừa chỉnh sẽ chưa được lưu lên máy chủ.',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(dialog, false),
              child: const Text('Tiếp tục chỉnh'),
            ),
            FilledButton(
              onPressed: () => Navigator.pop(dialog, true),
              child: const Text('Bỏ thay đổi'),
            ),
          ],
        ),
      );
      if (discard == true && context.mounted) Navigator.pop(context);
    },
    child: Scaffold(
      appBar: AppBar(title: const Text('Chế biến')),
      bottomNavigationBar: conflict == null
          ? null
          : KitchenConflictBar(conflict!, saving ? null : reload),
      body: SafeArea(
        child: loading
            ? const Center(child: CircularProgressIndicator())
            : failed
            ? Center(
                child: OutlinedButton(
                  onPressed: load,
                  child: const Text('Tải lại bản chế biến'),
                ),
              )
            : ListView(
                padding: const EdgeInsets.all(16),
                children: [
                  MealSectionTitle(widget.title),
                  Text(
                    'Đã chốt ${plan.settledCount} suất · ${ready.length}/${dishes.length} món đã nhập',
                  ),
                  const SizedBox(height: 12),
                  if (changedMenu)
                    const Text(
                      'Thực đơn hoặc bản chốt đã đổi. Chọn lại nguồn theo bản hiện hành.',
                    )
                  else if (revision > 0)
                    Text(
                      [
                        'Bản chế biến $revision',
                        if (staff.isNotEmpty) staff,
                      ].join(' · '),
                    ),
                  const MealSectionTitle(
                    '1. Chọn nguồn khi nấu',
                    subtitle:
                        'Mở từng món để chọn nguyên liệu, phiếu nhập và lô thực dùng.',
                  ),
                  for (final (index, dish) in dishes.indexed)
                    WorkflowCard(
                      title: dish.label,
                      subtitle: summary(dish),
                      onTap: saving ? null : () => edit(index),
                    ),
                  const SizedBox(height: 12),
                  FilledButton.icon(
                    onPressed: dirty && !saving && conflict == null
                        ? save
                        : null,
                    icon: const Icon(Icons.save_outlined),
                    label: Text(saving ? 'Đang lưu…' : 'Lưu chế biến'),
                  ),
                  if (dirty)
                    const Text(
                      'Có thay đổi chưa lưu. Lưu chế biến trước khi rời màn hình.',
                    ),
                  const MealSectionTitle(
                    '2. Ghi nhận phục vụ',
                    subtitle:
                        'Khi đã chia suất, dùng lại nguồn đã lưu để ghi số suất thực tế.',
                  ),
                  OutlinedButton.icon(
                    onPressed:
                        conflict == null &&
                            revision > 0 &&
                            !dirty &&
                            ready.isNotEmpty &&
                            !saving
                        ? serve
                        : null,
                    icon: const Icon(Icons.room_service_outlined),
                    label: const Text('Ghi nhận phục vụ'),
                  ),
                ],
              ),
      ),
    ),
  );

  String summary(ServingDishDraft dish) {
    final row = SchoolRecord(dish.fields);
    final items = row.records('ingredients');
    if (items.isEmpty) return 'Chưa chọn nguồn';
    final missing = items.where((i) => i.record('sourceGap') != null).length;
    return [
      if (row.text('actualRecipeVersionId') !=
          row.text('plannedRecipeVersionId'))
        row.text('actualName'),
      '${items.length} nguyên liệu',
      if (missing > 0) '$missing thiếu nguồn' else 'Đủ nguồn',
    ].join(' · ');
  }
}
