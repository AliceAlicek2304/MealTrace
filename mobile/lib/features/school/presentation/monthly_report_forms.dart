import 'package:flutter/material.dart';
import 'package:uuid/uuid.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/monthly_report.dart';
import '../domain/school_models.dart';
import 'kitchen_workflow_widgets.dart';
import 'monthly_report_data.dart';
import 'school_controller.dart';

const _meals = ['Breakfast', 'Lunch', 'Snack'];

class MonthlyReportFilters extends StatefulWidget {
  const MonthlyReportFilters({
    super.key,
    required this.initial,
    required this.classes,
  });

  final Map<String, Object?> initial;
  final List<SchoolRecord> classes;

  @override
  State<MonthlyReportFilters> createState() => _MonthlyReportFiltersState();
}

class _MonthlyReportFiltersState extends State<MonthlyReportFilters> {
  late String start = widget.initial['periodStart'] as String? ?? '';
  late String end = widget.initial['periodEnd'] as String? ?? '';
  late String classId = widget.initial['classId'] as String? ?? '';
  late String state = widget.initial['state'] as String? ?? '';

  void _apply() {
    if (start.isNotEmpty && end.isNotEmpty && start.compareTo(end) > 0) {
      workflowNotice(
        context,
        'Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.',
      );
      return;
    }
    Navigator.pop(context, <String, Object?>{
      if (start.isNotEmpty) 'periodStart': start,
      if (end.isNotEmpty) 'periodEnd': end,
      if (classId.isNotEmpty) 'classId': classId,
      if (state.isNotEmpty) 'state': state,
    });
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Bộ lọc báo cáo')),
    body: SafeArea(
      top: false,
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          WorkflowDate(
            label: 'Từ ngày',
            value: start,
            emptyAllowed: true,
            onChanged: (value) => setState(() => start = value),
          ),
          WorkflowDate(
            label: 'Đến ngày',
            value: end,
            emptyAllowed: true,
            onChanged: (value) => setState(() => end = value),
          ),
          DropdownButtonFormField<String>(
            initialValue:
                widget.classes.any((item) => item.text('id') == classId)
                ? classId
                : '',
            isExpanded: true,
            decoration: const InputDecoration(labelText: 'Lớp'),
            items: [
              const DropdownMenuItem(value: '', child: Text('Tất cả lớp')),
              for (final item in widget.classes)
                DropdownMenuItem(
                  value: item.text('id'),
                  child: Text(
                    '${item.text('name')} · ${item.text('schoolYear')}',
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
            ],
            onChanged: (value) => classId = value ?? '',
          ),
          const SizedBox(height: 12),
          DropdownButtonFormField<String>(
            initialValue: state,
            isExpanded: true,
            decoration: const InputDecoration(labelText: 'Trạng thái'),
            items: [
              const DropdownMenuItem(
                value: '',
                child: Text('Tất cả trạng thái'),
              ),
              for (final value in ['DRAFT', 'REJECTED', 'APPROVED'])
                DropdownMenuItem(
                  value: value,
                  child: Text(reportStateLabel(value)),
                ),
            ],
            onChanged: (value) => state = value ?? '',
          ),
        ],
      ),
    ),
    bottomNavigationBar: SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: MealActions(
          actions: [
            MealAction(
              'Bỏ lọc',
              () => Navigator.pop(context, <String, Object?>{}),
            ),
            MealAction('Áp dụng', _apply, primary: true),
          ],
        ),
      ),
    ),
  );
}

class MonthlyReportDraftForm extends StatefulWidget {
  const MonthlyReportDraftForm({
    super.key,
    required this.school,
    required this.classes,
    required this.creationKeys,
  });

  final SchoolController school;
  final List<SchoolRecord> classes;
  final Map<String, String> creationKeys;

  @override
  State<MonthlyReportDraftForm> createState() => _MonthlyReportDraftFormState();
}

class _MonthlyReportDraftFormState extends State<MonthlyReportDraftForm> {
  final extra = TextEditingController();
  final selectedClasses = <String>{};
  final mealTypes = <String>{'Lunch'};
  late String start;
  late String end;
  SchoolRecord? preview;
  bool busy = false;

  @override
  void initState() {
    super.initState();
    final date = schoolToday();
    final today = DateTime.parse(date);
    start = '${date.substring(0, 7)}-01';
    end = DateTime.utc(
      today.year,
      today.month + 1,
      0,
    ).toIso8601String().substring(0, 10);
  }

  @override
  void dispose() {
    extra.dispose();
    super.dispose();
  }

  void update(VoidCallback change) => setState(() {
    change();
    preview = null;
  });

  Future<void> chooseClasses() async {
    final selection = await openWorkflow<Set<String>>(
      context,
      _ReportClasses(classes: widget.classes, initial: selectedClasses),
    );
    if (mounted && selection != null) {
      update(
        () => selectedClasses
          ..clear()
          ..addAll(selection),
      );
    }
  }

  Future<void> submit({required bool save}) async {
    if (busy) return;
    final scope = MonthlyReportScope(start, end, selectedClasses, [
      ...mealTypes,
      ...extra.text
          .split(',')
          .map((name) => name.trim())
          .where((name) => name.isNotEmpty),
    ]);
    if (!scope.valid) {
      workflowNotice(
        context,
        'Chọn kỳ tối đa 31 ngày, 1–50 lớp và 1–10 loại bữa ăn hợp lệ.',
      );
      return;
    }
    setState(() => busy = true);
    final key = scope.input.toString();
    try {
      final result = await widget.school.execute(
        save
            ? SchoolOperation.createMonthlyReport
            : SchoolOperation.previewMonthlyReport,
        input: {
          ...scope.input,
          if (save)
            'clientRequestId': widget.creationKeys.putIfAbsent(
              key,
              const Uuid().v4,
            ),
        },
      );
      if (!mounted) return;
      if (save) {
        final id = result.summary.text('id');
        if (!validMonthlyReportId(id)) {
          throw const SchoolFailure('Không đọc được mã bản nháp.');
        }
        widget.creationKeys.remove(key);
        workflowNotice(context, 'Đã tạo bản nháp.');
        Navigator.pop(context, id);
      } else {
        setState(() => preview = result.summary);
      }
    } on SchoolFailure catch (failure) {
      if (mounted) workflowError(context, failure);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !busy,
    child: Scaffold(
      appBar: AppBar(title: const Text('Tạo bản nháp')),
      body: SafeArea(
        top: false,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            WorkflowDate(
              label: 'Từ ngày',
              value: start,
              enabled: !busy,
              onChanged: (value) => update(() => start = value),
            ),
            WorkflowDate(
              label: 'Đến ngày',
              value: end,
              enabled: !busy,
              onChanged: (value) => update(() => end = value),
            ),
            OutlinedButton(
              onPressed: busy ? null : chooseClasses,
              child: Text('Chọn lớp (${selectedClasses.length})'),
            ),
            const SizedBox(height: 12),
            Text('Bữa ăn', style: Theme.of(context).textTheme.titleMedium),
            for (final meal in _meals)
              CheckboxListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(mealName(meal)),
                value: mealTypes.contains(meal),
                onChanged: busy
                    ? null
                    : (checked) => update(() {
                        if (checked == true) {
                          mealTypes.add(meal);
                        } else {
                          mealTypes.remove(meal);
                        }
                      }),
              ),
            ExpansionTile(
              tilePadding: EdgeInsets.zero,
              title: const Text('Thêm loại bữa khác'),
              children: [
                TextField(
                  controller: extra,
                  enabled: !busy,
                  decoration: const InputDecoration(
                    labelText: 'Tên loại bữa, cách nhau bằng dấu phẩy',
                  ),
                  onChanged: (_) => setState(() => preview = null),
                ),
              ],
            ),
            if (preview case final data?) ...[
              const SizedBox(height: 12),
              Text(
                'Xem trước · ${data.records('meals').length} bữa theo lớp',
                style: Theme.of(context).textTheme.titleMedium,
              ),
              ReportIssueList([
                ...data.records('issues'),
                ...data
                    .records('meals')
                    .expand((meal) => meal.records('issues')),
              ]),
            ],
          ],
        ),
      ),
      bottomNavigationBar: _ReportFormFooter(
        child: MealActions(
          menuLabel: 'Thao tác bản nháp',
          actions: [
            MealAction('Xem trước', busy ? null : () => submit(save: false)),
            MealAction(
              'Lưu nháp',
              busy ? null : () => submit(save: true),
              primary: true,
            ),
          ],
        ),
      ),
    ),
  );
}

class _ReportClasses extends StatefulWidget {
  const _ReportClasses({required this.classes, required this.initial});

  final List<SchoolRecord> classes;
  final Set<String> initial;

  @override
  State<_ReportClasses> createState() => _ReportClassesState();
}

class _ReportFormFooter extends StatelessWidget {
  const _ReportFormFooter({required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) => AnimatedPadding(
    duration: const Duration(milliseconds: 150),
    padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
    child: Material(
      color: Theme.of(context).colorScheme.surface,
      child: SafeArea(
        top: false,
        minimum: const EdgeInsets.all(16),
        child: child,
      ),
    ),
  );
}

class _ReportClassesState extends State<_ReportClasses> {
  late final chosen = {...widget.initial};
  var search = '';

  @override
  Widget build(BuildContext context) {
    final matches = widget.classes
        .where(
          (item) => '${item.text('name')} ${item.text('schoolYear')}'
              .toLowerCase()
              .contains(search),
        )
        .toList();
    return Scaffold(
      appBar: AppBar(title: const Text('Chọn lớp')),
      body: SafeArea(
        top: false,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            children: [
              TextField(
                decoration: const InputDecoration(
                  labelText: 'Tìm theo lớp hoặc năm học',
                ),
                onChanged: (value) =>
                    setState(() => search = value.trim().toLowerCase()),
              ),
              const SizedBox(height: 8),
              if (matches.isEmpty) const Text('Không tìm thấy lớp.'),
              Expanded(
                child: ListView.builder(
                  itemCount: matches.length,
                  itemBuilder: (context, index) {
                    final item = matches[index];
                    final id = item.text('id');
                    return CheckboxListTile(
                      title: Text(item.text('name')),
                      subtitle: Text(item.text('schoolYear')),
                      value: chosen.contains(id),
                      onChanged: (value) {
                        if (value == true && chosen.length >= 50) {
                          workflowNotice(
                            context,
                            'Mỗi báo cáo chọn tối đa 50 lớp.',
                          );
                          return;
                        }
                        setState(() {
                          if (value == true) {
                            chosen.add(id);
                          } else {
                            chosen.remove(id);
                          }
                        });
                      },
                    );
                  },
                ),
              ),
            ],
          ),
        ),
      ),
      bottomNavigationBar: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: FilledButton(
            onPressed: () => Navigator.pop(context, chosen),
            child: Text('Xong (${chosen.length} lớp)'),
          ),
        ),
      ),
    );
  }
}

class ReportTextForm extends StatefulWidget {
  const ReportTextForm({
    super.key,
    required this.title,
    this.field,
    this.description,
    this.initial = '',
    this.keyboardType = TextInputType.text,
    required this.submit,
  });

  final String title;
  final String? field;
  final String? description;
  final String initial;
  final TextInputType keyboardType;
  final Future<String> Function(String value) submit;

  @override
  State<ReportTextForm> createState() => _ReportTextFormState();
}

class _ReportTextFormState extends State<ReportTextForm> {
  late final input = TextEditingController(text: widget.initial);
  bool busy = false;

  Future<void> confirm() async {
    if (busy) return;
    final text = input.text.trim();
    if (widget.field != null && text.isEmpty) {
      workflowNotice(
        context,
        'Nhập ${widget.field!.toLowerCase()} để tiếp tục.',
      );
      return;
    }
    setState(() => busy = true);
    try {
      final result = await widget.submit(text);
      if (mounted) Navigator.pop(context, result);
    } on SchoolFailure catch (failure) {
      if (mounted) {
        workflowError(context, failure);
        if (failure.status == 409) Navigator.pop(context);
      }
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  void dispose() {
    input.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !busy,
    child: Scaffold(
      appBar: AppBar(title: Text(widget.title)),
      body: SafeArea(
        top: false,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            if (widget.description case final description?) ...[
              Text(description),
              const SizedBox(height: 12),
            ],
            if (widget.field case final field?)
              TextField(
                enabled: !busy,
                controller: input,
                keyboardType: widget.keyboardType,
                maxLength: field == 'Lý do' ? 2000 : null,
                maxLines: field == 'Lý do' ? 3 : 1,
                decoration: InputDecoration(labelText: field),
                onSubmitted: (_) => confirm(),
              ),
          ],
        ),
      ),
      bottomNavigationBar: _ReportFormFooter(
        child: FilledButton(
          onPressed: busy ? null : confirm,
          child: Text(widget.title),
        ),
      ),
    ),
  );
}

class MonthlyRecomputeForm extends StatefulWidget {
  const MonthlyRecomputeForm({
    super.key,
    required this.submit,
    this.latestMealDate,
  });
  final Future<String> Function(String validAt, String knownAt, String reason)
  submit;
  final String? latestMealDate;

  @override
  State<MonthlyRecomputeForm> createState() => _MonthlyRecomputeFormState();
}

class _MonthlyRecomputeFormState extends State<MonthlyRecomputeForm> {
  final reason = TextEditingController();
  DateTime? validAt;
  DateTime? knownAt;
  bool busy = false;

  @override
  void initState() {
    super.initState();
    knownAt = DateTime.now().toUtc();
    validAt = widget.latestMealDate == null
        ? knownAt
        : DateTime.tryParse('${widget.latestMealDate}T23:59:00+07:00');
  }

  Future<void> selectTime({required bool effective}) async {
    final current = effective ? validAt : knownAt;
    final selected = (current ?? DateTime.now().toUtc()).add(
      const Duration(hours: 7),
    );
    final date = await showDatePicker(
      context: context,
      initialDate: DateTime(selected.year, selected.month, selected.day),
      firstDate: DateTime(1900),
      lastDate: DateTime(2100, 12, 31),
    );
    if (date == null || !mounted) return;
    final time = await showTimePicker(
      context: context,
      initialTime: TimeOfDay(hour: selected.hour, minute: selected.minute),
    );
    if (time == null || !mounted) return;
    final utc = DateTime.utc(
      date.year,
      date.month,
      date.day,
      time.hour,
      time.minute,
    ).subtract(const Duration(hours: 7));
    setState(() {
      if (effective) {
        validAt = utc;
      } else {
        knownAt = utc;
      }
    });
  }

  Future<void> save() async {
    final valid = validAt;
    final known = knownAt;
    if (busy) return;
    final validation = monthlyRecomputeValidationMessage(
      validAt: valid,
      knownAt: known,
      reason: reason.text,
      latestMealDate: widget.latestMealDate,
    );
    if (validation != null) {
      workflowNotice(context, validation);
      return;
    }
    setState(() => busy = true);
    try {
      final id = await widget.submit(
        valid!.toIso8601String(),
        known!.toIso8601String(),
        reason.text.trim(),
      );
      if (mounted) Navigator.pop(context, id);
    } on SchoolFailure catch (failure) {
      if (mounted) {
        workflowError(context, failure);
        if (failure.status == 409) Navigator.pop(context);
      }
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  void dispose() {
    reason.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !busy,
    child: Scaffold(
      appBar: AppBar(title: const Text('Tính lại báo cáo')),
      body: SafeArea(
        top: false,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            const Text('Thời gian theo giờ Việt Nam (UTC+7).'),
            if (widget.latestMealDate != null)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 8),
                child: Text(
                  'Ngày bữa ăn cuối trong bản đã duyệt: ${shortDate(widget.latestMealDate!)}. '
                  'Mốc hiệu lực cần bao phủ ngày này; hệ thống vẫn kiểm tra '
                  'tính đầy đủ của dữ liệu lịch sử.',
                ),
              ),
            ListTile(
              title: const Text('Hiệu lực tại'),
              subtitle: Text(
                validAt == null
                    ? 'Chưa chọn'
                    : schoolTimestamp(validAt!.toIso8601String()),
              ),
              trailing: const Icon(Icons.schedule),
              onTap: busy ? null : () => selectTime(effective: true),
            ),
            ListTile(
              title: const Text('Dữ liệu biết đến'),
              subtitle: Text(
                knownAt == null
                    ? 'Chưa chọn'
                    : schoolTimestamp(knownAt!.toIso8601String()),
              ),
              trailing: const Icon(Icons.schedule),
              onTap: busy ? null : () => selectTime(effective: false),
            ),
            const Padding(
              padding: EdgeInsets.symmetric(vertical: 8),
              child: Text(
                'Mốc hiệu lực không được sau mốc dữ liệu biết đến. '
                'Mốc dữ liệu biết đến không được sau hiện tại.',
              ),
            ),
            TextField(
              controller: reason,
              enabled: !busy,
              maxLength: 2000,
              maxLines: 3,
              decoration: const InputDecoration(labelText: 'Lý do tính lại'),
            ),
          ],
        ),
      ),
      bottomNavigationBar: _ReportFormFooter(
        child: FilledButton(
          onPressed: busy ? null : save,
          child: const Text('Tạo bản tính lại'),
        ),
      ),
    ),
  );
}
