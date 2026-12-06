import 'package:flutter/material.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/monthly_report.dart';
import '../domain/school_models.dart';
import 'kitchen_workflow_widgets.dart';
import 'monthly_report_forms.dart';
import 'school_controller.dart';

class MonthlyReportScopes extends StatefulWidget {
  const MonthlyReportScopes({
    super.key,
    required this.school,
    required this.reportId,
    required this.scope,
    required this.names,
  });

  final SchoolController school;
  final String reportId;
  final SchoolRecord scope;
  final Map<String, String> names;

  @override
  State<MonthlyReportScopes> createState() => _MonthlyReportScopesState();
}

class _MonthlyReportScopesState extends State<MonthlyReportScopes> {
  final grants = <SchoolRecord>[];
  final userId = TextEditingController();
  String classId = '';
  bool busy = false;

  Future<void> chooseInspector() async {
    final selected = await openWorkflow<SchoolRecord>(
      context,
      WorkflowChooser(
        controller: widget.school,
        operation: SchoolOperation.users,
        title: 'Tìm tài khoản thanh tra',
        label: (user) => user.text('fullName'),
        subtitle: (user) => user.text('email'),
        searchable: true,
        accept: (user) =>
            user.values('roles').isEmpty &&
            user.text('status') == 'ACTIVE' &&
            user.text('inspectorAccessUntil').compareTo(schoolToday()) >= 0,
      ),
    );
    if (mounted && selected != null) userId.text = selected.text('id');
  }

  Future<void> grant() async {
    if (busy) return;
    final account = userId.text.trim();
    if (!validMonthlyReportId(account) || classId.isEmpty) {
      workflowNotice(context, 'Chọn lớp và tài khoản thanh tra hợp lệ.');
      return;
    }
    setState(() => busy = true);
    try {
      final saved = await widget.school.execute(
        SchoolOperation.grantMonthlyReportScope,
        context: {'id': widget.reportId},
        input: {
          'userId': account,
          'classId': classId,
          'fromDate': widget.scope.text('periodStart'),
          'throughDate': widget.scope.text('periodEnd'),
        },
      );
      if (mounted) {
        if (!validMonthlyReportId(saved.summary.text('id'))) {
          throw const SchoolFailure('Không đọc được mã quyền đã cấp.');
        }
        setState(() => grants.add(saved.summary));
        workflowNotice(context, 'Đã cấp quyền đọc cho lớp đã chọn.');
      }
    } on SchoolFailure catch (failure) {
      if (mounted) workflowError(context, failure);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  Future<void> revoke([String? id]) async {
    final removed = await openWorkflow<String>(
      context,
      ReportTextForm(
        title: 'Thu hồi quyền',
        field: 'Mã quyền đã cấp',
        initial: id ?? '',
        submit: (value) async {
          if (!validMonthlyReportId(value)) {
            throw const SchoolFailure('Nhập mã quyền hợp lệ.');
          }
          await widget.school.execute(
            SchoolOperation.revokeMonthlyReportScope,
            context: {'id': widget.reportId, 'scopeId': value},
          );
          return value;
        },
      ),
    );
    if (mounted && removed != null) {
      setState(() => grants.removeWhere((item) => item.text('id') == removed));
      workflowNotice(context, 'Đã thu hồi quyền đọc.');
    }
  }

  @override
  void dispose() {
    userId.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Quyền đọc của thanh tra')),
    body: SafeArea(
      top: false,
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const Text(
            'Thanh tra cần quyền đọc tất cả lớp trong suốt kỳ báo cáo.',
          ),
          const SizedBox(height: 12),
          OutlinedButton(
            onPressed: busy ? null : chooseInspector,
            child: const Text('Tìm tài khoản'),
          ),
          TextField(
            enabled: !busy,
            controller: userId,
            decoration: const InputDecoration(
              labelText: 'Mã tài khoản thanh tra',
            ),
          ),
          const SizedBox(height: 12),
          DropdownButtonFormField<String>(
            isExpanded: true,
            decoration: const InputDecoration(labelText: 'Lớp cấp quyền'),
            items: [
              for (final id
                  in widget.scope.values('classIds').whereType<String>())
                DropdownMenuItem(
                  value: id,
                  child: Text(
                    widget.names[id] ?? id,
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
            ],
            onChanged: busy ? null : (id) => classId = id ?? '',
          ),
          const SizedBox(height: 12),
          MealActions(
            menuLabel: 'Quản lý quyền',
            actions: [
              MealAction('Cấp quyền', busy ? null : grant, primary: true),
              MealAction('Thu hồi theo mã', busy ? null : () => revoke()),
            ],
          ),
          for (final item in grants)
            Card(
              child: ListTile(
                title: Text(widget.names[item.text('classId')] ?? 'Lớp đã cấp'),
                subtitle: SelectableText(item.text('id')),
                trailing: IconButton(
                  onPressed: busy ? null : () => revoke(item.text('id')),
                  icon: const Icon(Icons.remove_circle_outline),
                  tooltip: 'Thu hồi quyền',
                ),
              ),
            ),
        ],
      ),
    ),
  );
}
