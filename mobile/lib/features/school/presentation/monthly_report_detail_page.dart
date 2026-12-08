import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/monthly_report.dart';
import '../domain/school_models.dart';
import 'kitchen_workflow_widgets.dart';
import 'monthly_report_data.dart';
import 'monthly_report_forms.dart';
import 'monthly_report_scopes.dart';
import 'school_controller.dart';

class MonthlyReportDetailPage extends StatefulWidget {
  const MonthlyReportDetailPage({
    super.key,
    required this.school,
    required this.reference,
    required this.names,
  });

  final SchoolController school;
  final MonthlyReportReference reference;
  final Map<String, String> names;

  @override
  State<MonthlyReportDetailPage> createState() =>
      _MonthlyReportDetailPageState();
}

class _MonthlyReportDetailPageState extends State<MonthlyReportDetailPage> {
  late Future<SchoolResult> current;
  Future<SchoolResult>? approved;
  Future<SchoolResult>? recomputed;
  late String artifact = widget.reference.artifactId;
  bool busy = false;

  bool get isAdmin => widget.school.allows(SchoolOperation.monthlyReports);
  String get id => widget.reference.id;

  Future<SchoolResult> _view(
    SchoolOperation operation, [
    String artifactId = '',
  ]) => widget.school.execute(
    operation,
    context: MonthlyReportReference(id, artifactId: artifactId).query,
  );

  Future<SchoolResult> _current() => isAdmin
      ? _view(SchoolOperation.monthlyReportDraft)
      : _view(SchoolOperation.monthlyReportView);

  Future<SchoolResult> _readApproved() => widget.school.execute(
    SchoolOperation.monthlyReportDraft,
    context: {'id': id, 'view': 'as-approved'},
  );

  @override
  void initState() {
    super.initState();
    current = _current();
  }

  void refresh() => setState(() {
    current = _current();
    approved = null;
    recomputed = null;
  });

  Future<void> review(
    SchoolRecord draft,
    SchoolOperation operation,
    String label,
  ) async {
    final revise = operation == SchoolOperation.reviseMonthlyReport;
    final saved = await openWorkflow<String>(
      context,
      ReportTextForm(
        title: label,
        field: revise ? null : 'Lý do',
        description: 'Thao tác trên phiên bản ${draft.number('version')}.',
        submit: (reason) async {
          try {
            await widget.school.execute(
              operation,
              context: {'id': id},
              input: {
                ...monthlyDraftGuard(draft),
                if (!revise) 'reason': reason,
              },
            );
          } on SchoolFailure catch (failure) {
            if (failure.status == 409 && mounted) refresh();
            rethrow;
          }
          return 'saved';
        },
      ),
    );
    if (mounted && saved != null) {
      workflowNotice(context, switch (operation) {
        SchoolOperation.approveMonthlyReport => 'Đã phê duyệt báo cáo.',
        SchoolOperation.rejectMonthlyReport => 'Đã từ chối báo cáo.',
        _ => 'Đã tạo phiên bản mới.',
      });
      refresh();
    }
  }

  Future<void> version(int newest) async {
    await openWorkflow<String>(
      context,
      ReportTextForm(
        title: 'Xem phiên bản trước',
        field: 'Phiên bản',
        description: 'Chọn phiên bản từ 1 đến ${newest - 1}.',
        keyboardType: TextInputType.number,
        submit: (value) async {
          final number = int.tryParse(value);
          if (number == null || number < 1 || number >= newest) {
            throw const SchoolFailure('Nhập số phiên bản hợp lệ.');
          }
          final result = await widget.school.execute(
            SchoolOperation.monthlyReportVersion,
            context: {'id': id, 'version': number},
          );
          final payload = result.summary.record('payload');
          if (payload == null) {
            throw const SchoolFailure('Không đọc được phiên bản này.');
          }
          if (mounted) {
            await openWorkflow<void>(
              context,
              Scaffold(
                appBar: AppBar(title: Text('Phiên bản $number')),
                body: SafeArea(
                  top: false,
                  child: ListView(
                    padding: const EdgeInsets.all(16),
                    children: [
                      MonthlyReportData(payload: payload, names: widget.names),
                    ],
                  ),
                ),
              ),
            );
          }
          return 'read';
        },
      ),
    );
  }

  Future<void> recalculate(SchoolRecord data) async {
    final id = await openWorkflow<String>(
      context,
      MonthlyRecomputeForm(
        latestMealDate: latestMonthlyMealDate(
          data
                  .record('document')
                  ?.record('payload')
                  ?.record('projection')
                  ?.records('meals') ??
              const [],
        ),
        submit: (validAt, knownAt, reason) async {
          try {
            final result = await widget.school.execute(
              SchoolOperation.recomputeMonthlyReport,
              context: {'id': this.id},
              input: {
                'expectedVersion': data.record('document')!.number('version'),
                'approvedHash': data.text('approvedHash'),
                'validAt': validAt,
                'knownAt': knownAt,
                'reason': reason,
              },
            );
            final artifactId =
                result.summary.record('document')?.text('artifactId') ?? '';
            if (!validMonthlyReportId(artifactId)) {
              throw const SchoolFailure('Không đọc được mã bản tính lại.');
            }
            return artifactId;
          } on SchoolFailure catch (failure) {
            if (failure.status == 409 && mounted) refresh();
            rethrow;
          }
        },
      ),
    );
    if (id != null && mounted) {
      _showArtifact(id);
      workflowNotice(context, 'Đã tạo bản tính lại.');
    }
  }

  void _showArtifact(String id) => setState(() {
    artifact = id;
    recomputed = _view(SchoolOperation.monthlyReportView, id);
  });

  Future<void> openArtifact() async {
    final id = await openWorkflow<String>(
      context,
      ReportTextForm(
        title: 'Mở bản tính lại',
        field: 'Mã bản tính lại',
        submit: (value) async {
          if (!validMonthlyReportId(value)) {
            throw const SchoolFailure('Nhập mã bản tính lại hợp lệ.');
          }
          return value;
        },
      ),
    );
    if (id != null && mounted) _showArtifact(id);
  }

  Future<void> trace(String artifactId) async {
    await openWorkflow<void>(
      context,
      _MonthlyTracePage(
        school: widget.school,
        reference: MonthlyReportReference(id, artifactId: artifactId),
        names: widget.names,
      ),
    );
  }

  Future<void> export(String format, String artifactId) async {
    if (busy) return;
    setState(() => busy = true);
    try {
      final pdf = format == 'pdf';
      final data = await _view(
        pdf
            ? SchoolOperation.monthlyReportPdf
            : SchoolOperation.monthlyReportCsv,
        artifactId,
      );
      final bytes = data.bytes;
      if (bytes == null) {
        throw const SchoolFailure('Không nhận được tệp báo cáo.');
      }
      if (!mounted) return;
      final name =
          'MealTrace-${artifactId.isEmpty ? 'da-duyet-$id' : 'tinh-lai-$artifactId'}.$format';
      final saved = await const MethodChannel('mealtrace/report_files')
          .invokeMethod<bool>('save', {
            'name': name,
            'mimeType': pdf ? 'application/pdf' : 'text/csv',
            'bytes': bytes,
          });
      if (mounted && saved == true) {
        workflowNotice(context, 'Đã lưu tệp báo cáo.');
      }
    } on SchoolFailure catch (failure) {
      if (mounted) workflowError(context, failure);
    } on PlatformException {
      if (mounted) {
        workflowNotice(
          context,
          'Không lưu được tệp. Hãy chọn thư mục khác và thử lại.',
        );
      }
    } on MissingPluginException {
      if (mounted) workflowNotice(context, 'Thiết bị chưa hỗ trợ lưu tệp.');
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  Widget fileActions(String artifactId) => MealActions(
    menuLabel: 'Truy nguồn và xuất tệp',
    actions: [
      MealAction('Truy nguồn', busy ? null : () => trace(artifactId)),
      MealAction('Xuất CSV', busy ? null : () => export('csv', artifactId)),
      MealAction('Xuất PDF', busy ? null : () => export('pdf', artifactId)),
    ],
  );

  Widget metadata({
    int versionNumber = 0,
    String approvedAt = '',
    String reason = '',
  }) => Card(
    child: ExpansionTile(
      title: const Text('Thông tin báo cáo'),
      children: [
        ListTile(title: const Text('Mã báo cáo'), subtitle: SelectableText(id)),
        if (versionNumber > 0)
          ListTile(title: Text('Phiên bản $versionNumber')),
        if (versionNumber > 1 && isAdmin)
          ListTile(
            title: const Text('Xem phiên bản trước'),
            trailing: const Icon(Icons.history),
            onTap: () => version(versionNumber),
          ),
        if (approvedAt.isNotEmpty)
          ListTile(
            title: const Text('Ngày duyệt'),
            subtitle: Text(schoolTimestamp(approvedAt)),
          ),
        if (reason.isNotEmpty)
          ListTile(title: const Text('Lý do duyệt'), subtitle: Text(reason)),
      ],
    ),
  );

  Widget frozen(SchoolRecord data) {
    final document = isAdmin ? data.record('document') : data;
    final payload = document?.record('payload');
    if (payload == null) return const Text('Không đọc được bản đã duyệt.');
    final scope = payload.record('projection')?.record('scope');
    final active = artifact;
    if (active.isNotEmpty) {
      recomputed ??= _view(SchoolOperation.monthlyReportView, active);
    }
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text('Bản đã duyệt', style: Theme.of(context).textTheme.titleLarge),
        MonthlyReportData(payload: payload, names: widget.names),
        const SizedBox(height: 8),
        fileActions(''),
        if (isAdmin && document != null && data.text('approvedHash').isNotEmpty)
          FilledButton(
            onPressed: busy ? null : () => recalculate(data),
            child: const Text('Tính lại báo cáo'),
          ),
        const SizedBox(height: 12),
        metadata(
          versionNumber: document?.number('version') ?? 0,
          approvedAt: document?.text(isAdmin ? 'approvedAt' : 'at') ?? '',
          reason: document?.text('reason') ?? '',
        ),
        if (isAdmin && scope != null)
          WorkflowCard(
            title: 'Quyền đọc của thanh tra',
            onTap: () => openWorkflow<void>(
              context,
              MonthlyReportScopes(
                school: widget.school,
                reportId: id,
                scope: scope,
                names: widget.names,
              ),
            ),
          ),
        const SizedBox(height: 16),
        Text('Bản tính lại', style: Theme.of(context).textTheme.titleLarge),
        TextButton(
          onPressed: busy ? null : openArtifact,
          child: const Text('Mở bản tính lại theo mã'),
        ),
        if (active.isNotEmpty)
          FutureBuilder<SchoolResult>(
            future: recomputed,
            builder: (context, snapshot) => WorkflowResultView(
              snapshot: snapshot,
              onRetry: () => _showArtifact(active),
              builder: (result) {
                final item = result.summary;
                final recalculated = item.record('payload');
                final comparison = item.record('comparison');
                if (recalculated == null) {
                  return const Text('Không đọc được bản tính lại.');
                }
                return Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    MonthlyReportData(
                      payload: recalculated,
                      names: widget.names,
                    ),
                    if (comparison != null)
                      MonthlyReportComparison(
                        comparison: comparison,
                        original: payload,
                        recomputed: recalculated,
                      ),
                    Card(
                      child: ExpansionTile(
                        title: const Text('Thông tin bản tính lại'),
                        children: [
                          ListTile(
                            title: const Text('Mã bản tính lại'),
                            subtitle: SelectableText(active),
                          ),
                          if (item.text('validAt').isNotEmpty)
                            ListTile(
                              title: const Text('Hiệu lực tại'),
                              subtitle: Text(
                                schoolTimestamp(item.text('validAt')),
                              ),
                            ),
                          if (item.text('knownAt').isNotEmpty)
                            ListTile(
                              title: const Text('Ghi nhận dữ liệu đến'),
                              subtitle: Text(
                                schoolTimestamp(item.text('knownAt')),
                              ),
                            ),
                          if (item.text('referenceStatus') ==
                              'UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE')
                            const ListTile(
                              title: Text(
                                'Chưa có nhóm tuổi để đối chiếu chuẩn dinh dưỡng.',
                              ),
                            ),
                        ],
                      ),
                    ),
                    fileActions(active),
                  ],
                );
              },
            ),
          ),
      ],
    );
  }

  Widget draft(SchoolRecord item) {
    final payload = item.record('payload');
    if (payload == null) return const Text('Không đọc được bản nháp.');
    final canReview = item.text('state') == 'DRAFT';
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(
          '${reportStateLabel(item.text('state'))} · Phiên bản ${item.text('version')}',
          style: Theme.of(context).textTheme.titleLarge,
        ),
        MonthlyReportData(payload: payload, names: widget.names),
        MealActions(
          menuLabel: 'Thao tác báo cáo',
          actions: [
            MealAction(
              'Tạo bản mới',
              () => review(
                item,
                SchoolOperation.reviseMonthlyReport,
                'Tạo bản mới',
              ),
            ),
            if (canReview) ...[
              MealAction(
                'Từ chối',
                () => review(
                  item,
                  SchoolOperation.rejectMonthlyReport,
                  'Từ chối',
                ),
              ),
              MealAction(
                'Phê duyệt',
                () => review(
                  item,
                  SchoolOperation.approveMonthlyReport,
                  'Phê duyệt',
                ),
                primary: true,
              ),
            ],
          ],
        ),
        metadata(versionNumber: item.number('version')),
      ],
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Chi tiết báo cáo')),
    body: SafeArea(
      top: false,
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          if (busy) const LinearProgressIndicator(),
          FutureBuilder<SchoolResult>(
            future: current,
            builder: (context, snapshot) => WorkflowResultView(
              snapshot: snapshot,
              onRetry: refresh,
              builder: (result) {
                if (!isAdmin) return frozen(result.summary);
                if (result.summary.text('state') != 'APPROVED') {
                  return draft(result.summary);
                }
                return FutureBuilder<SchoolResult>(
                  future: approved ??= _readApproved(),
                  builder: (context, snapshot) => WorkflowResultView(
                    snapshot: snapshot,
                    onRetry: () => setState(() => approved = _readApproved()),
                    builder: (approvedResult) => frozen(approvedResult.summary),
                  ),
                );
              },
            ),
          ),
        ],
      ),
    ),
  );
}

class _MonthlyTracePage extends StatefulWidget {
  const _MonthlyTracePage({
    required this.school,
    required this.reference,
    required this.names,
  });

  final SchoolController school;
  final MonthlyReportReference reference;
  final Map<String, String> names;

  @override
  State<_MonthlyTracePage> createState() => _MonthlyTracePageState();
}

class _MonthlyTracePageState extends State<_MonthlyTracePage> {
  late Future<SchoolResult> request = _load();

  Future<SchoolResult> _load() => widget.school.execute(
    SchoolOperation.monthlyReportTrace,
    context: widget.reference.query,
  );

  @override
  Widget build(BuildContext context) {
    final title = widget.reference.artifactId.isEmpty
        ? 'Truy nguồn · Bản đã duyệt'
        : 'Truy nguồn · Bản tính lại';
    return FutureBuilder<SchoolResult>(
      future: request,
      builder: (context, state) {
        final projection = state.data?.summary.record('projection');
        if (projection != null) {
          return MonthlyReportMealsPage(
            title: title,
            projection: projection,
            names: widget.names,
            trace: true,
          );
        }
        return Scaffold(
          appBar: AppBar(title: Text(title)),
          body: Padding(
            padding: const EdgeInsets.all(16),
            child: WorkflowResultView(
              snapshot: state,
              onRetry: () => setState(() => request = _load()),
              builder: (_) => const Text('Không đọc được dữ liệu truy nguồn.'),
            ),
          ),
        );
      },
    );
  }
}
