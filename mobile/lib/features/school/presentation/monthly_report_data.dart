import 'package:flutter/material.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/monthly_report.dart';
import '../domain/school_models.dart';
import 'kitchen_workflow_widgets.dart';

String reportStateLabel(String value) => switch (value) {
  'DRAFT' => 'Bản nháp',
  'REJECTED' => 'Đã từ chối',
  'APPROVED' => 'Đã duyệt',
  _ => 'Chưa rõ',
};

String reportPeriod(SchoolRecord? scope) {
  if (scope == null) return '';
  final start = shortDate(scope.text('periodStart'));
  final end = shortDate(scope.text('periodEnd'));
  return start.isEmpty || end.isEmpty ? '' : '$start – $end';
}

String reportClasses(SchoolRecord? scope, Map<String, String> names) {
  final classes = scope?.values('classIds').whereType<String>().toList() ?? [];
  if (classes.isEmpty) return '';
  if (classes.every((id) => names[id]?.isNotEmpty == true)) {
    return classes.map((id) => names[id]!).join(', ');
  }
  return '${classes.length} lớp';
}

const _nutrients = {
  'kcal': 'Năng lượng (kcal)',
  'proteinG': 'Đạm (g)',
  'fatG': 'Chất béo (g)',
  'carbG': 'Carbohydrate (g)',
};

const _issues = {
  'NO_APPLICABLE_MEALS': 'Không có bữa ăn phù hợp trong kỳ và lớp đã chọn.',
  'MISSING_SETTLEMENT': 'Thiếu dữ liệu chốt suất.',
  'MISSING_SERVING': 'Thiếu bản ghi phục vụ thực tế.',
  'MISSING_PINNED_SETTLEMENT': 'Thiếu bản chốt đã dùng khi phục vụ.',
  'STALE_PINNED_SETTLEMENT': 'Bản chốt đã dùng khác bản hiện hành.',
  'MISSING_SERVED_DISH': 'Thiếu món thực phục vụ.',
  'MISSING_ACTUAL_USE': 'Thiếu nguyên liệu thực tế của món.',
  'MISSING_NUTRIENT_VERSION': 'Thiếu phiên bản dinh dưỡng của nguyên liệu.',
  'SOURCE_ALLOCATION_INCOMPLETE': 'Một phần nguyên liệu chưa có nguồn.',
  'MISSING_SOURCE': 'Thiếu thông tin phiếu nguồn.',
  'SOURCE_INGREDIENT_MISMATCH': 'Phiếu nguồn không khớp nguyên liệu đã dùng.',
  'MISSING_GAP_REASON': 'Thiếu lý do cho lượng chưa có nguồn.',
  'SOURCE_BALANCE': 'Tổng lượng phân bổ không khớp lượng đã dùng.',
  'UNIT_FAMILY_MISMATCH': 'Đơn vị không cùng nhóm.',
  'UNSUPPORTED_UNIT': 'Đơn vị không được hỗ trợ.',
  'NUTRIENT_INGREDIENT_MISMATCH':
      'Phiên bản dinh dưỡng không khớp nguyên liệu.',
  'MISSING_DENSITY': 'Thiếu hệ số quy đổi thể tích sang khối lượng.',
  'INVALID_QUANTITY': 'Lượng nguyên liệu không hợp lệ.',
  'INVALID_WEIGHT_BASIS': 'Cách xác định khối lượng không hợp lệ.',
  'INVALID_EDIBLE_FRACTION': 'Tỷ lệ phần ăn được không hợp lệ.',
  'UNKNOWN_FAT': 'Thiếu dữ liệu chất béo.',
  'UNKNOWN_CARBOHYDRATE': 'Thiếu dữ liệu carbohydrate.',
};

const _inputNames = {
  'MEAL': 'Bữa ăn',
  'SERVING_VERSION': 'Phiên bản phục vụ',
  'SETTLEMENT': 'Bản chốt suất',
  'INPUT_ID': 'Nguyên liệu thực tế',
  'NUTRIENT_VERSION': 'Phiên bản dinh dưỡng',
  'SOURCE_VERSION': 'Phiên bản phiếu nguồn',
  'SUPPLIER_REVISION': 'Phiên bản nhà cung cấp',
  'SUPPLIER_NAME': 'Tên nhà cung cấp',
};

String _value(Object? value) => value is num ? '$value' : 'Chưa có đủ dữ liệu';

class ReportIssueList extends StatelessWidget {
  const ReportIssueList(this.issues, {super.key});

  final List<SchoolRecord> issues;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      for (final message
          in issues
              .map(
                (item) =>
                    _issues[item.text('code')] ?? 'Có dữ liệu cần kiểm tra.',
              )
              .toSet())
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 3),
          child: Text(message),
        ),
    ],
  );
}

class MonthlyReportData extends StatelessWidget {
  const MonthlyReportData({
    super.key,
    required this.payload,
    required this.names,
  });

  final SchoolRecord payload;
  final Map<String, String> names;

  @override
  Widget build(BuildContext context) {
    final projection = payload.record('projection');
    final scope = projection?.record('scope');
    final meals = projection?.records('meals') ?? [];
    final totals = payload.record('totals');
    final complete = payload.text('completenessStatus') == 'COMPLETE';
    final issues = payload.records('issues');
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Card(
          child: Padding(
            padding: const EdgeInsets.all(14),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                MealStatus(
                  complete ? 'Đầy đủ' : 'Thiếu dữ liệu',
                  positive: complete,
                ),
                const SizedBox(height: 8),
                Text(reportPeriod(scope)),
                if (reportClasses(scope, names).isNotEmpty)
                  Text(reportClasses(scope, names)),
                if (meals.isNotEmpty) ...[
                  const Divider(),
                  Text('Suất đã chốt · ${_value(totals?['settledPortions'])}'),
                  Text(
                    'Suất món thực phục vụ · ${_value(totals?['servedDishPortions'])}',
                  ),
                  if ((totals?.number('missingSettlementMeals') ?? 0) > 0)
                    Text(
                      'Thiếu chốt suất ở ${totals!.number('missingSettlementMeals')} bữa.',
                    ),
                  if ((totals?.number('missingServingMeals') ?? 0) > 0)
                    Text(
                      'Thiếu bản ghi phục vụ ở ${totals!.number('missingServingMeals')} bữa.',
                    ),
                ],
                ReportIssueList(issues),
                if (meals.isEmpty &&
                    !issues.any(
                      (item) => item.text('code') == 'NO_APPLICABLE_MEALS',
                    ))
                  const Text('Không có bữa ăn trong phạm vi đã chọn.'),
              ],
            ),
          ),
        ),
        if (meals.isNotEmpty)
          Card(
            child: ExpansionTile(
              title: const Text('Dinh dưỡng'),
              children: [
                for (final item in _nutrients.entries)
                  ListTile(
                    title: Text(item.value),
                    subtitle: Text(
                      _value(reportNutrientTotal(totals?.record(item.key))),
                    ),
                  ),
              ],
            ),
          ),
        if (meals.isNotEmpty)
          Card(
            child: WorkflowCard(
              title: 'Bữa ăn trong kỳ',
              subtitle: '${meals.length} bản ghi theo lớp',
              onTap: () => openWorkflow<void>(
                context,
                MonthlyReportMealsPage(
                  title: 'Bữa ăn trong kỳ',
                  projection: projection!,
                  names: names,
                ),
              ),
            ),
          ),
      ],
    );
  }
}

class MonthlyReportMealsPage extends StatelessWidget {
  const MonthlyReportMealsPage({
    super.key,
    required this.title,
    required this.projection,
    required this.names,
    this.trace = false,
  });

  final String title;
  final SchoolRecord projection;
  final Map<String, String> names;
  final bool trace;

  @override
  Widget build(BuildContext context) {
    final meals = projection.records('meals');
    return Scaffold(
      appBar: AppBar(title: Text(title)),
      body: SafeArea(
        top: false,
        child: meals.isEmpty
            ? const Center(
                child: Padding(
                  padding: EdgeInsets.all(16),
                  child: Text('Không có bữa ăn trong phạm vi đã chọn.'),
                ),
              )
            : ListView.builder(
                padding: const EdgeInsets.all(16),
                itemCount: meals.length,
                itemBuilder: (context, index) =>
                    _ReportMeal(meal: meals[index], names: names, trace: trace),
              ),
      ),
    );
  }
}

class _ReportMeal extends StatefulWidget {
  const _ReportMeal({
    required this.meal,
    required this.names,
    required this.trace,
  });

  final SchoolRecord meal;
  final Map<String, String> names;
  final bool trace;

  @override
  State<_ReportMeal> createState() => _ReportMealState();
}

class _ReportMealState extends State<_ReportMeal> {
  bool open = false;

  @override
  Widget build(BuildContext context) {
    final meal = widget.meal;
    final serving = meal.record('serving');
    final pinned = meal.record('pinnedSettlement');
    final classId = meal.text('classId');
    return Card(
      child: ExpansionTile(
        key: PageStorageKey('${meal.text('mealDayId')}:$classId'),
        title: Text(
          '${shortDate(meal.text('date'))} · ${mealName(meal.text('mealType'))}',
        ),
        subtitle: widget.names[classId] == null
            ? null
            : Text(
                widget.names[classId]!,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
              ),
        onExpansionChanged: (value) => setState(() => open = value),
        children: [
          if (open)
            Padding(
              padding: const EdgeInsets.fromLTRB(14, 0, 14, 12),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  if (widget.trace &&
                      widget.names[classId] == null &&
                      classId.isNotEmpty)
                    Text('Mã lớp · $classId'),
                  Text(
                    'Suất chốt hiện hành · ${_value(meal.record('latestSettlement')?['count'])}',
                  ),
                  Text(
                    'Suất thực phục vụ · ${_value(meal['mealLevelServedPortions'])}',
                  ),
                  if (pinned != null)
                    Text(
                      'Bản chốt dùng khi phục vụ · ${pinned.text('version')} · ${pinned.text('count')} suất',
                    ),
                  ReportIssueList(meal.records('issues')),
                  if (serving != null)
                    if (widget.trace) ...[
                      Text('Mã phiên phục vụ · ${serving.text('servingId')}'),
                      Text(
                        'Nhân sự phụ trách · ${serving.text('responsibleStaffId').isEmpty ? 'Chưa có mã nhân sự' : serving.text('responsibleStaffId')}',
                      ),
                    ],
                  if (serving != null)
                    for (final (index, dish)
                        in serving.records('dishes').indexed)
                      ExpansionTile(
                        tilePadding: EdgeInsets.zero,
                        title: Text(
                          'Món ${index + 1} · ${dish.text('servedPortions')} suất',
                        ),
                        children: [
                          if (dish.text('substitutionReason').isNotEmpty)
                            Text(dish.text('substitutionReason')),
                          ReportIssueList(dish.records('issues')),
                          for (final use in dish.records('ingredientUses'))
                            _SourceUse(use: use, trace: widget.trace),
                        ],
                      ),
                ],
              ),
            ),
        ],
      ),
    );
  }
}

class _SourceUse extends StatelessWidget {
  const _SourceUse({required this.use, required this.trace});

  final SchoolRecord use;
  final bool trace;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 8),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(
          use.text('ingredientName').trim().isEmpty
              ? 'Nguyên liệu chưa có tên'
              : use.text('ingredientName'),
          style: Theme.of(context).textTheme.titleSmall,
        ),
        Text(
          '${use.text('quantity')} ${use.text('unit')}',
          style: Theme.of(context).textTheme.titleSmall,
        ),
        if (trace)
          ExpansionTile(
            tilePadding: EdgeInsets.zero,
            title: const Text('Mã nguyên liệu và dinh dưỡng'),
            children: [
              SelectableText('Mã nguyên liệu · ${use.text('ingredientId')}'),
              if (use.text('nutrientVersionId').isNotEmpty)
                SelectableText(
                  'Bản dinh dưỡng · ${use.text('nutrientVersionId')}',
                ),
            ],
          ),
        if (use['missingQuantity'] is num &&
            (use['missingQuantity'] as num) > 0)
          Text(
            'Thiếu nguồn · ${use.text('missingQuantity')} ${use.text('unit')} · ${use.text('missingReason')}',
          ),
        for (final allocation in use.records('allocations'))
          _Allocation(allocation: allocation, trace: trace),
        ReportIssueList(use.records('issues')),
      ],
    ),
  );
}

class _Allocation extends StatelessWidget {
  const _Allocation({required this.allocation, required this.trace});

  final SchoolRecord allocation;
  final bool trace;

  @override
  Widget build(BuildContext context) {
    final source = allocation.record('source');
    final name = source?.text('supplierName') ?? '';
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          '${allocation.text('quantity')} ${allocation.text('unit')} · ${name.isEmpty ? 'Chưa có thông tin nhà cung cấp' : name}',
        ),
        if (source != null)
          Text(
            [
              shortDate(source.text('referenceDate')),
              if (source.text('deliveryRef').isNotEmpty)
                'Phiếu ${source.text('deliveryRef')}',
              if (source.text('lotRef').isNotEmpty)
                'Lô ${source.text('lotRef')}',
            ].where((item) => item.isNotEmpty).join(' · '),
          ),
        if (trace)
          ExpansionTile(
            tilePadding: EdgeInsets.zero,
            title: const Text('Mã phiếu và phiên bản'),
            children: [
              SelectableText(
                'Bản phiếu nguồn · ${allocation.text('sourceEntryVersionId')}',
              ),
              if (source != null)
                SelectableText(
                  'Bản nhà cung cấp · ${source.text('supplierRevisionId')}',
                ),
            ],
          ),
      ],
    );
  }
}

class MonthlyReportComparison extends StatelessWidget {
  const MonthlyReportComparison({
    super.key,
    required this.comparison,
    required this.original,
    required this.recomputed,
  });

  final SchoolRecord comparison;
  final SchoolRecord original;
  final SchoolRecord recomputed;

  @override
  Widget build(BuildContext context) => Card(
    child: ExpansionTile(
      title: const Text('So sánh với bản đã duyệt'),
      children: [
        for (final delta in comparison.records('nutrientDeltas'))
          _NutrientDelta(
            delta: delta,
            original: original.record('totals'),
            recomputed: recomputed.record('totals'),
          ),
        for (final change in comparison.records('inputDifferences'))
          ExpansionTile(
            title: Text(
              _inputNames[change.text('kind')] ?? 'Thay đổi dữ liệu đầu vào',
            ),
            childrenPadding: const EdgeInsets.fromLTRB(16, 0, 16, 12),
            children: [
              SelectableText(
                'Đã duyệt · ${change['approvedValue'] ?? 'Chưa có'}',
              ),
              SelectableText(
                'Tính lại · ${change['recomputedValue'] ?? 'Chưa có'}',
              ),
              if (change.text('reason').isNotEmpty) Text(change.text('reason')),
            ],
          ),
        if (comparison.records('nutrientDeltas').isEmpty &&
            comparison.records('inputDifferences').isEmpty)
          const ListTile(title: Text('Không ghi nhận thay đổi.')),
      ],
    ),
  );
}

class _NutrientDelta extends StatelessWidget {
  const _NutrientDelta({required this.delta, this.original, this.recomputed});

  final SchoolRecord delta;
  final SchoolRecord? original;
  final SchoolRecord? recomputed;

  @override
  Widget build(BuildContext context) {
    final key = delta.text('nutrient');
    final before = reportNutrientTotal(original?.record(key));
    final after = reportNutrientTotal(recomputed?.record(key));
    return ListTile(
      title: Text(_nutrients[key] ?? 'Chỉ số dinh dưỡng'),
      subtitle: before != null && after != null
          ? Text(
              'Đã duyệt · $before\nTính lại · $after\nChênh lệch · ${_value(delta['delta'])}',
            )
          : const Text('Chưa đủ dữ liệu để so sánh chỉ số này.'),
    );
  }
}
