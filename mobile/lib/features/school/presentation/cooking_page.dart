import 'package:flutter/material.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/school_models.dart';
import '../domain/serving_draft.dart';
import 'kitchen_workflow_widgets.dart';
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

  Future<void> load() async {
    setState(() {
      loading = true;
      failed = false;
    });
    try {
      final result = await widget.controller.execute(
        SchoolOperation.cookingPreparation,
        input: {
          'mealDayId': widget.creation['mealDayId'],
          'classId': widget.creation['classId'],
        },
      );
      if (!mounted) return;
      final detail = result.summary;
      revision = detail.number('revision');
      staff = detail.text('staffName');
      changedMenu =
          detail.text('menuVersionId') != widget.creation['menuVersionId'] ||
          detail.text('settlementId') != widget.creation['settlementId'];
      if (!changedMenu) {
        final saved = {
          for (final d in detail.records('dishes'))
            d.text('plannedRecipeVersionId'): d,
        };
        dishes = [
          for (final dish in widget.dishes)
            if (saved[dish.fields['plannedRecipeVersionId']] case final row?)
              restoreDish(dish.label, row, detail)
            else
              dish,
        ];
      }
    } on SchoolFailure catch (error) {
      if (mounted && error.status != 404) {
        failed = true;
        workflowError(context, error);
      }
    } finally {
      if (mounted) setState(() => loading = false);
    }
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
        settledCount: widget.settledCount,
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
    if (saving || ready.isEmpty || !dirty) return;
    setState(() => saving = true);
    try {
      final result = await widget.controller.execute(
        SchoolOperation.savePreparation,
        input: {
          ...widget.creation,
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
      if (mounted) workflowError(context, error);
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
        settledCount: widget.settledCount,
        creation: {...widget.creation, 'preparationRevision': revision},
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
                    'Đã chốt ${widget.settledCount} suất · ${ready.length}/${dishes.length} món đã nhập',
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
                    onPressed: dirty && !saving ? save : null,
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
                        revision > 0 && !dirty && ready.isNotEmpty && !saving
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
