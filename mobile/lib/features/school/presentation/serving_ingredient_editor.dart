import 'package:flutter/material.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/school_models.dart';
import '../domain/serving_draft.dart';
import 'kitchen_workflow_widgets.dart';
import 'school_controller.dart';

class ServingIngredientEditor extends StatefulWidget {
  const ServingIngredientEditor({
    super.key,
    required this.controller,
    required this.date,
    this.initial,
  });

  final SchoolController controller;
  final String date;
  final SchoolRecord? initial;

  @override
  State<ServingIngredientEditor> createState() =>
      _ServingIngredientEditorState();
}

class _ServingIngredientEditorState extends State<ServingIngredientEditor> {
  bool showGapError = false;
  late String ingredientId = widget.initial?.text('ingredientId') ?? '';
  late String name = widget.initial?.text('ingredientName') ?? '';
  late String unit = widget.initial?.text('unit') ?? 'g';
  late String basis = widget.initial?.text('weightBasis') ?? 'gross';
  late String nutrientId = widget.initial?.text('nutrientVersionId') ?? '';
  late final quantity = TextEditingController(
    text: widget.initial?.text('quantity'),
  );
  late final reason = TextEditingController(
    text: widget.initial?.record('sourceGap')?.text('reason'),
  );
  late final allocations = [
    for (final line
        in widget.initial?.records('allocations') ?? const <SchoolRecord>[])
      _Allocation(
        id: line.text('sourceEntryVersionId'),
        label: line.text('sourceLabel'),
        unit: line.text('unit'),
        value: line.text('quantity'),
      ),
  ];

  @override
  void dispose() {
    quantity.dispose();
    reason.dispose();
    for (final row in allocations) {
      row.amount.dispose();
    }
    super.dispose();
  }

  Future<void> chooseIngredient() async {
    FocusManager.instance.primaryFocus?.unfocus();
    final item = await openWorkflow<SchoolRecord>(
      context,
      WorkflowChooser(
        controller: widget.controller,
        operation: SchoolOperation.ingredients,
        title: 'Chọn nguyên liệu',
        searchable: true,
        label: (item) => item.title,
        accept: (item) => servingUnitGroup(item.text('unit')).isNotEmpty,
      ),
    );
    if (!mounted || item == null || item.text('id') == ingredientId) return;
    setState(() {
      ingredientId = item.text('id');
      name = item.title;
      unit = servingUnitGroup(item.text('unit'));
      nutrientId = '';
      final previousRows = List<_Allocation>.of(allocations);
      allocations.clear();
      WidgetsBinding.instance.addPostFrameCallback((_) {
        for (final row in previousRows) {
          row.amount.dispose();
        }
      });
    });
  }

  Future<void> addSource() async {
    FocusManager.instance.primaryFocus?.unfocus();
    final item = await openWorkflow<SchoolRecord>(
      context,
      WorkflowChooser(
        controller: widget.controller,
        operation: SchoolOperation.sourceReceipts,
        title: 'Chọn phiếu nguồn',
        filter: {'ingredientId': ingredientId, 'to': widget.date},
        label: (item) => item.text('supplierName'),
        subtitle: (item) => [
          shortDate(item.text('referenceDate')),
          '${item.text('quantity')} ${item.text('unit')}',
          item.text('deliveryRef'),
          item.text('lotRef'),
        ].where((value) => value.isNotEmpty).join(' · '),
        accept: (item) =>
            DateTime.tryParse(item.text('referenceDate')) != null &&
            item.text('referenceDate').compareTo(widget.date) <= 0 &&
            servingUnitGroup(item.text('unit')) == servingUnitGroup(unit) &&
            !allocations.any((row) => row.id == item.text('versionId')),
      ),
    );
    if (!mounted || item == null || item.text('versionId').isEmpty) return;
    final remaining = (servingQuantity(quantity.text) ?? 0) - allocated;
    setState(
      () => allocations.add(
        _Allocation(
          id: item.text('versionId'),
          value: remaining > 0
              ? double.parse(remaining.toStringAsFixed(6)).toString()
              : null,
          label: [
            item.text('supplierName'),
            shortDate(item.text('referenceDate')),
            item.text('deliveryRef'),
            item.text('lotRef'),
          ].where((part) => part.isNotEmpty).join(' · '),
          unit: unit,
        ),
      ),
    );
  }

  double get allocated => allocations.fold(0, (sum, row) {
    final value = servingQuantity(row.amount.text) ?? 0;
    final base = row.unit == 'kg' || row.unit == 'l' ? value * 1000 : value;
    return sum + (unit == 'kg' || unit == 'l' ? base / 1000 : base);
  });

  void save() {
    final total = servingQuantity(quantity.text);
    if (ingredientId.isEmpty ||
        total == null ||
        allocations.any((row) => servingQuantity(row.amount.text) == null)) {
      workflowNotice(context, 'Chọn nguyên liệu và nhập định lượng hợp lệ.');
      return;
    }
    final missing = double.parse((total - allocated).toStringAsFixed(6));
    if (missing < 0) {
      workflowNotice(
        context,
        'Tổng lượng theo phiếu vượt quá lượng thực dùng.',
      );
      return;
    }
    if (missing > 0 && reason.text.trim().isEmpty) {
      setState(() => showGapError = true);
      return;
    }
    Navigator.of(context).pop(
      SchoolRecord({
        'ingredientId': ingredientId,
        'ingredientName': name,
        'nutrientVersionId': nutrientId.isEmpty ? null : nutrientId,
        'quantity': total,
        'unit': unit,
        'weightBasis': basis,
        'allocations': [
          for (final row in allocations)
            {
              'sourceEntryVersionId': row.id,
              'sourceLabel': row.label,
              'quantity': servingQuantity(row.amount.text),
              'unit': row.unit,
            },
        ],
        'sourceGap': missing > 0
            ? {
                'missingQuantity': missing,
                'unit': unit,
                'reason': reason.text.trim(),
              }
            : null,
      }),
    );
  }

  @override
  Widget build(BuildContext context) {
    final total = servingQuantity(quantity.text) ?? 0;
    final difference = double.parse((total - allocated).toStringAsFixed(6));
    return Scaffold(
      appBar: AppBar(title: const Text('Lượng nguyên liệu thực dùng')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            WorkflowCard(
              title: name.isEmpty
                  ? (ingredientId.isEmpty
                        ? 'Chọn nguyên liệu'
                        : 'Nguyên liệu đã ghi')
                  : name,
              onTap: chooseIngredient,
            ),
            const SizedBox(height: 12),
            TextField(
              controller: quantity,
              decoration: InputDecoration(labelText: 'Lượng thực dùng ($unit)'),
              keyboardType: const TextInputType.numberWithOptions(
                decimal: true,
              ),
              onChanged: (_) => setState(() {}),
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<String>(
              initialValue: basis,
              isExpanded: true,
              decoration: const InputDecoration(labelText: 'Loại khối lượng'),
              items: const [
                DropdownMenuItem(value: 'gross', child: Text('Trước sơ chế')),
                DropdownMenuItem(value: 'edible', child: Text('Phần ăn được')),
              ],
              onChanged: (value) => setState(() => basis = value ?? 'gross'),
            ),
            const SizedBox(height: 16),
            const MealSectionTitle('Phiếu nguồn thực tế'),
            for (final (index, row) in allocations.indexed)
              Padding(
                key: ValueKey(row.id),
                padding: const EdgeInsets.only(bottom: 12),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          TextField(
                            controller: row.amount,
                            keyboardType: const TextInputType.numberWithOptions(
                              decimal: true,
                            ),
                            decoration: InputDecoration(
                              labelText: 'Phiếu ${index + 1} (${row.unit})',
                            ),
                            onChanged: (_) => setState(() {}),
                          ),
                          if (row.label.isNotEmpty)
                            Padding(
                              padding: const EdgeInsets.only(top: 6),
                              child: Text(
                                row.label,
                                style: Theme.of(context).textTheme.bodySmall,
                              ),
                            ),
                        ],
                      ),
                    ),
                    IconButton(
                      tooltip: 'Bỏ phiếu nguồn ${index + 1}',
                      icon: const Icon(Icons.close),
                      onPressed: () {
                        setState(() => allocations.removeAt(index));
                        WidgetsBinding.instance.addPostFrameCallback(
                          (_) => row.amount.dispose(),
                        );
                      },
                    ),
                  ],
                ),
              ),
            OutlinedButton.icon(
              onPressed: ingredientId.isEmpty ? null : addSource,
              icon: const Icon(Icons.add),
              label: const Text('Thêm phiếu nguồn'),
            ),
            if (difference > 0) ...[
              const SizedBox(height: 12),
              TextField(
                controller: reason,
                onChanged: (_) {
                  if (showGapError) setState(() => showGapError = false);
                },
                maxLength: 500,
                decoration: InputDecoration(
                  labelText: 'Lý do thiếu $difference $unit',
                  errorMaxLines: 3,
                  errorText: showGapError && reason.text.trim().isEmpty
                      ? 'Nhập lý do cho phần chưa có phiếu nguồn.'
                      : null,
                ),
              ),
            ],
            const SizedBox(height: 12),
            FilledButton(onPressed: save, child: const Text('Lưu nguyên liệu')),
          ],
        ),
      ),
    );
  }
}

class _Allocation {
  _Allocation({
    required this.id,
    required this.label,
    required this.unit,
    String? value,
  }) : amount = TextEditingController(text: value);

  final String id;
  final String label;
  final String unit;
  final TextEditingController amount;
}
