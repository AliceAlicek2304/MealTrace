import 'package:flutter/material.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/monthly_report.dart';
import '../domain/school_models.dart';
import 'kitchen_workflow_widgets.dart';
import 'monthly_report_data.dart';
import 'monthly_report_detail_page.dart';
import 'monthly_report_forms.dart';
import 'school_controller.dart';

class MonthlyReportsPage extends StatefulWidget {
  const MonthlyReportsPage({super.key, required this.school});

  final SchoolController school;

  @override
  State<MonthlyReportsPage> createState() => _MonthlyReportsPageState();
}

class _MonthlyReportsPageState extends State<MonthlyReportsPage> {
  final lookup = TextEditingController();
  final creationKeys = <String, String>{};
  var filters = <String, Object?>{};
  var page = 1;
  late Future<SchoolResult> reports;
  late Future<SchoolResult> classes;
  bool get isAdmin => widget.school.allows(SchoolOperation.monthlyReports);

  @override
  void initState() {
    super.initState();
    if (isAdmin) {
      reports = _load();
      classes = _classes();
    }
  }

  Future<SchoolResult> _classes() =>
      widget.school.execute(SchoolOperation.assignedClasses);

  Future<SchoolResult> _load() => widget.school.execute(
    SchoolOperation.monthlyReports,
    input: {...filters, 'page': page, 'pageSize': 20},
  );

  void refresh([int? nextPage]) => setState(() {
    page = nextPage ?? page;
    reports = _load();
  });

  @override
  void dispose() {
    lookup.dispose();
    super.dispose();
  }

  Future<void> _open(
    MonthlyReportReference reference,
    Map<String, String> names,
  ) async {
    await openWorkflow<void>(
      context,
      MonthlyReportDetailPage(
        school: widget.school,
        reference: reference,
        names: names,
      ),
    );
    if (mounted && isAdmin) refresh();
  }

  Future<void> _create(
    List<SchoolRecord> available,
    Map<String, String> names,
  ) async {
    final id = await openWorkflow<String>(
      context,
      MonthlyReportDraftForm(
        school: widget.school,
        classes: available,
        creationKeys: creationKeys,
      ),
    );
    if (mounted && id != null) await _open(MonthlyReportReference(id), names);
  }

  Future<void> _filters(List<SchoolRecord> available) async {
    final applied = await openWorkflow<Map<String, Object?>>(
      context,
      MonthlyReportFilters(initial: filters, classes: available),
    );
    if (applied == null || !mounted) return;
    filters = applied;
    refresh(1);
  }

  Widget _lookupCard() => Card(
    child: Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TextField(
            controller: lookup,
            decoration: const InputDecoration(
              labelText: 'Mã hoặc liên kết báo cáo',
            ),
            textInputAction: TextInputAction.go,
            onSubmitted: (_) => _openLookup(),
          ),
          const SizedBox(height: 12),
          FilledButton(onPressed: _openLookup, child: const Text('Mở báo cáo')),
        ],
      ),
    ),
  );

  void _openLookup() {
    final reference = MonthlyReportReference.parse(lookup.text);
    if (reference == null) {
      workflowNotice(context, 'Nhập mã hoặc liên kết báo cáo hợp lệ.');
      return;
    }
    _open(reference, const {});
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Báo cáo tháng')),
    body: SafeArea(
      top: false,
      child: isAdmin
          ? FutureBuilder<SchoolResult>(
              future: classes,
              builder: (context, classState) {
                final available = classState.data?.records ?? [];
                final names = {
                  for (final item in available)
                    item.text('id'): item.text('name'),
                };
                return ListView(
                  padding: const EdgeInsets.all(16),
                  children: [
                    MealActions(
                      menuLabel: 'Báo cáo và bộ lọc',
                      actions: [
                        MealAction(
                          'Tạo bản nháp',
                          available.isEmpty
                              ? null
                              : () => _create(available, names),
                          primary: true,
                        ),
                        MealAction(
                          filters.isEmpty
                              ? 'Bộ lọc'
                              : 'Bộ lọc (${filters.length})',
                          () => _filters(available),
                        ),
                      ],
                    ),
                    if (classState.hasError)
                      TextButton(
                        onPressed: () => setState(() => classes = _classes()),
                        child: const Text('Tải lại danh sách lớp'),
                      ),
                    if (classState.connectionState != ConnectionState.done)
                      const LinearProgressIndicator(),
                    const SizedBox(height: 12),
                    FutureBuilder<SchoolResult>(
                      future: reports,
                      builder: (context, snapshot) => WorkflowResultView(
                        snapshot: snapshot,
                        onRetry: refresh,
                        builder: (result) => Column(
                          children: [
                            if (result.records.isEmpty)
                              const Text('Không có báo cáo phù hợp.'),
                            for (final report in result.records)
                              Card(
                                child: ListTile(
                                  title: Text(reportPeriod(report)),
                                  subtitle: Text(
                                    [
                                          reportClasses(report, names),
                                          reportStateLabel(
                                            report.text('state'),
                                          ),
                                        ]
                                        .where((value) => value.isNotEmpty)
                                        .join(' · '),
                                  ),
                                  trailing: const Icon(Icons.chevron_right),
                                  onTap: () => _open(
                                    MonthlyReportReference(report.text('id')),
                                    names,
                                  ),
                                ),
                              ),
                            if (page > 1 ||
                                page * result.pageSize < result.total)
                              MealActions(
                                actions: [
                                  MealAction(
                                    'Trang trước',
                                    page > 1 ? () => refresh(page - 1) : null,
                                  ),
                                  MealAction(
                                    'Trang sau',
                                    page * result.pageSize < result.total
                                        ? () => refresh(page + 1)
                                        : null,
                                  ),
                                ],
                                menuLabel: 'Phân trang',
                              ),
                          ],
                        ),
                      ),
                    ),
                  ],
                );
              },
            )
          : ListView(
              padding: const EdgeInsets.all(16),
              children: [_lookupCard()],
            ),
    ),
  );
}
