import 'package:flutter/material.dart';

import '../domain/school_models.dart';
import 'school_controller.dart';

const _attendanceStatuses = <String, String>{
  'UNMARKED': 'Chưa điểm danh',
  'PRESENT': 'Có mặt',
  'LATE': 'Đi muộn',
  'ABSENT': 'Vắng mặt',
};

class TeacherAttendancePage extends StatefulWidget {
  const TeacherAttendancePage({
    super.key,
    required this.repository,
    required this.roles,
    required this.onUnauthorized,
  });

  final SchoolRepository repository;
  final List<String> roles;
  final Future<void> Function() onUnauthorized;

  @override
  State<TeacherAttendancePage> createState() => _TeacherAttendancePageState();
}

class _TeacherAttendancePageState extends State<TeacherAttendancePage> {
  late final SchoolController controller;
  final search = TextEditingController();
  List<SchoolRecord> classes = const [];
  List<_AttendanceDraft> saved = const [];
  List<_AttendanceDraft> draft = const [];
  String? classId;
  String date = schoolToday();
  String? error;
  bool loadingClasses = true;
  bool loadingAttendance = false;
  bool saving = false;
  int classPickerRevision = 0;
  int loadGeneration = 0;

  bool get hasChanges {
    if (draft.length != saved.length) return true;
    for (var index = 0; index < draft.length; index++) {
      if (!draft[index].sameAs(saved[index])) return true;
    }
    return false;
  }

  int get presentCount => draft
      .where((row) => row.status == 'PRESENT' || row.status == 'LATE')
      .length;
  int get lateCount => draft.where((row) => row.status == 'LATE').length;
  int get absentCount => draft.where((row) => row.status == 'ABSENT').length;
  int get unmarkedCount =>
      draft.where((row) => row.status == 'UNMARKED').length;

  @override
  void initState() {
    super.initState();
    controller = SchoolController(
      widget.repository,
      widget.roles,
      widget.onUnauthorized,
    );
    loadClasses();
  }

  @override
  void dispose() {
    loadGeneration++;
    controller.dispose();
    search.dispose();
    super.dispose();
  }

  Future<void> loadClasses() async {
    setState(() {
      loadingClasses = true;
      error = null;
    });
    try {
      final result = await controller.execute(SchoolOperation.assignedClasses);
      if (!mounted) return;
      final availableClasses = result.records
          .where((record) => record.text('id').isNotEmpty)
          .toList(growable: false);
      final firstClassId = availableClasses.isEmpty
          ? null
          : availableClasses.first.text('id');
      setState(() {
        classes = availableClasses;
        classId = firstClassId;
        loadingClasses = false;
      });
      if (classId != null) await loadAttendance();
    } on SchoolFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        loadingClasses = false;
        error = failure.message;
      });
    }
  }

  Future<void> loadAttendance() async {
    final selectedClassId = classId;
    if (selectedClassId == null) return;
    final generation = ++loadGeneration;
    setState(() {
      loadingAttendance = true;
      error = null;
    });
    try {
      final result = await controller.execute(
        SchoolOperation.teacherAttendance,
        context: {'classId': selectedClassId},
        input: {'date': date},
      );
      if (!mounted || generation != loadGeneration) return;
      final rows = result.records.map(_AttendanceDraft.fromRecord).toList();
      setState(() {
        saved = List.unmodifiable(rows);
        draft = List.unmodifiable(rows);
        loadingAttendance = false;
      });
    } on SchoolFailure catch (failure) {
      if (!mounted || generation != loadGeneration) return;
      setState(() {
        loadingAttendance = false;
        error = failure.message;
      });
    }
  }

  Future<bool> confirmDiscard() async {
    if (!hasChanges) return true;
    return await showDialog<bool>(
          context: context,
          builder: (context) => AlertDialog(
            title: const Text('Bỏ thay đổi chưa lưu?'),
            content: const Text(
              'Các cập nhật điểm danh hiện tại chưa được lưu.',
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.pop(context, false),
                child: const Text('Ở lại'),
              ),
              FilledButton(
                onPressed: () => Navigator.pop(context, true),
                child: const Text('Bỏ thay đổi'),
              ),
            ],
          ),
        ) ??
        false;
  }

  Future<void> changeScope({String? nextClassId, String? nextDate}) async {
    if (nextClassId == classId && nextDate == date) return;
    if (!await confirmDiscard()) {
      if (mounted) setState(() => classPickerRevision++);
      return;
    }
    if (!mounted) return;
    setState(() {
      classId = nextClassId ?? classId;
      date = nextDate ?? date;
      saved = const [];
      draft = const [];
    });
    await loadAttendance();
  }

  Future<void> chooseDate() async {
    final selected = await showDatePicker(
      context: context,
      initialDate: DateTime.parse(date),
      firstDate: DateTime(1),
      lastDate: DateTime.parse(schoolToday()),
      helpText: 'Chọn ngày điểm danh',
    );
    if (selected != null) {
      await changeScope(nextDate: _dateString(selected));
    }
  }

  void updateRow(
    String studentId,
    _AttendanceDraft Function(_AttendanceDraft) update,
  ) {
    final index = draft.indexWhere((row) => row.studentId == studentId);
    if (index < 0) return;
    setState(() {
      final rows = [...draft];
      rows[index] = update(rows[index]);
      draft = List.unmodifiable(rows);
    });
  }

  void setStatus(String studentId, String status) => updateRow(
    studentId,
    (row) => row.copyWith(
      status: status,
      note: status == 'UNMARKED' ? '' : row.note,
    ),
  );

  void markAllPresent() {
    setState(() {
      draft = List.unmodifiable(
        draft.map((row) => row.copyWith(status: 'PRESENT')).toList(),
      );
    });
  }

  Future<void> saveAttendance() async {
    final selectedClassId = classId;
    if (selectedClassId == null || !hasChanges || saving || draft.isEmpty) {
      return;
    }
    setState(() => saving = true);
    try {
      await controller.execute(
        SchoolOperation.saveTeacherAttendance,
        input: {
          'classId': selectedClassId,
          'date': date,
          'records': draft
              .map(
                (row) => {
                  'studentId': row.studentId,
                  'status': row.status == 'UNMARKED' ? null : row.status,
                  'note': row.note.trim().isEmpty ? null : row.note.trim(),
                },
              )
              .toList(),
        },
      );
      if (!mounted) return;
      setState(() {
        saved = List.unmodifiable(draft);
        saving = false;
      });
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(const SnackBar(content: Text('Đã lưu điểm danh lớp.')));
    } on SchoolFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        saving = false;
        error = failure.message;
      });
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(failure.message)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final visibleRows = draft.where((row) {
      final query = search.text.trim().toLowerCase();
      return query.isEmpty ||
          '${row.fullName} ${row.studentCode}'.toLowerCase().contains(query);
    }).toList();

    return Scaffold(
      appBar: AppBar(
        title: const Text('Điểm danh trẻ'),
        actions: [
          IconButton(
            tooltip: 'Tải lại',
            onPressed: loadingAttendance || loadingClasses
                ? null
                : () async {
                    if (await confirmDiscard()) await loadAttendance();
                  },
            icon: const Icon(Icons.refresh),
          ),
        ],
      ),
      body: SafeArea(
        child: loadingClasses
            ? const Center(child: CircularProgressIndicator())
            : error != null && classes.isEmpty
            ? _LoadError(message: error!, onRetry: loadClasses)
            : classes.isEmpty
            ? const Center(
                child: Padding(
                  padding: EdgeInsets.all(24),
                  child: Text('Tài khoản chưa được phân công lớp.'),
                ),
              )
            : _buildContent(visibleRows),
      ),
      bottomNavigationBar: classes.isEmpty
          ? null
          : SafeArea(
              child: Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
                child: FilledButton.icon(
                  onPressed: hasChanges && !saving && !loadingAttendance
                      ? saveAttendance
                      : null,
                  icon: saving
                      ? const SizedBox(
                          width: 18,
                          height: 18,
                          child: CircularProgressIndicator(strokeWidth: 2),
                        )
                      : const Icon(Icons.save_outlined),
                  label: Text(saving ? 'Đang lưu…' : 'Lưu điểm danh'),
                ),
              ),
            ),
    );
  }

  Widget _buildContent(List<_AttendanceDraft> visibleRows) {
    return ListView(
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 20),
      children: [
        Text(
          'Ghi nhận hiện diện thực tế của trẻ theo lớp và ngày học. Dữ liệu này độc lập với số suất ăn và báo vắng của phụ huynh.',
          style: Theme.of(context).textTheme.bodyMedium,
        ),
        const SizedBox(height: 16),
        DropdownButtonFormField<String>(
          key: ValueKey('attendance-class-$classId-$classPickerRevision'),
          initialValue: classId,
          decoration: const InputDecoration(
            labelText: 'Lớp được phân công',
            border: OutlineInputBorder(),
          ),
          items: classes
              .map(
                (item) => DropdownMenuItem(
                  value: item.text('id'),
                  child: Text(
                    [
                      item.text('name'),
                      item.text('schoolYear'),
                    ].where((value) => value.isNotEmpty).join(' · '),
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
              )
              .toList(),
          onChanged: saving || loadingAttendance
              ? null
              : (value) =>
                    value == null ? null : changeScope(nextClassId: value),
        ),
        const SizedBox(height: 12),
        OutlinedButton.icon(
          onPressed: saving || loadingAttendance ? null : chooseDate,
          icon: const Icon(Icons.calendar_month_outlined),
          label: Text('Ngày học: ${_formatDate(date)}'),
        ),
        if (draft.isNotEmpty) ...[
          const SizedBox(height: 12),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              _CountChip(label: 'Sĩ số', count: draft.length),
              _CountChip(label: 'Có mặt', count: presentCount),
              _CountChip(label: 'Đi muộn', count: lateCount),
              _CountChip(label: 'Vắng', count: absentCount),
              _CountChip(label: 'Chưa điểm danh', count: unmarkedCount),
            ],
          ),
          const SizedBox(height: 12),
          Row(
            children: [
              Expanded(
                child: TextField(
                  controller: search,
                  decoration: const InputDecoration(
                    labelText: 'Tìm trẻ',
                    prefixIcon: Icon(Icons.search),
                    border: OutlineInputBorder(),
                  ),
                  onChanged: (_) => setState(() {}),
                ),
              ),
              const SizedBox(width: 8),
              IconButton.filledTonal(
                tooltip: 'Đánh dấu cả lớp có mặt',
                onPressed: saving || loadingAttendance ? null : markAllPresent,
                icon: const Icon(Icons.done_all),
              ),
            ],
          ),
        ],
        if (loadingAttendance)
          const Padding(
            padding: EdgeInsets.all(32),
            child: Center(child: CircularProgressIndicator()),
          )
        else if (error != null)
          _LoadError(message: error!, onRetry: loadAttendance)
        else if (draft.isEmpty)
          const Padding(
            padding: EdgeInsets.all(24),
            child: Center(
              child: Text('Lớp chưa có trẻ ghi danh trong ngày này.'),
            ),
          )
        else if (visibleRows.isEmpty)
          const Padding(
            padding: EdgeInsets.all(24),
            child: Center(child: Text('Không tìm thấy trẻ phù hợp.')),
          )
        else ...[
          if (hasChanges)
            Padding(
              padding: const EdgeInsets.only(top: 12, bottom: 4),
              child: Text(
                'Có thay đổi chưa lưu.',
                style: TextStyle(color: Theme.of(context).colorScheme.error),
              ),
            ),
          for (final row in visibleRows) _studentCard(row),
        ],
      ],
    );
  }

  Widget _studentCard(_AttendanceDraft row) {
    final colors = Theme.of(context).colorScheme;
    return Card(
      key: ValueKey('attendance-card-$classId-$date-${row.studentId}'),
      margin: const EdgeInsets.only(top: 10),
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                CircleAvatar(
                  backgroundColor: colors.secondaryContainer,
                  foregroundColor: colors.onSecondaryContainer,
                  child: Text(row.fullName.isEmpty ? '?' : row.fullName[0]),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        row.fullName,
                        style: Theme.of(context).textTheme.titleSmall?.copyWith(
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                      if (row.studentCode.isNotEmpty)
                        Text(
                          row.studentCode,
                          style: Theme.of(context).textTheme.bodySmall,
                        ),
                    ],
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<String>(
              key: ValueKey('attendance-status-${row.studentId}-${row.status}'),
              initialValue: row.status,
              decoration: const InputDecoration(
                labelText: 'Tình trạng điểm danh',
                border: OutlineInputBorder(),
              ),
              items: _attendanceStatuses.entries
                  .map(
                    (entry) => DropdownMenuItem(
                      value: entry.key,
                      child: Text(entry.value),
                    ),
                  )
                  .toList(),
              onChanged: saving
                  ? null
                  : (value) {
                      if (value != null) setStatus(row.studentId, value);
                    },
            ),
            const SizedBox(height: 10),
            TextFormField(
              key: ValueKey('attendance-note-$classId-$date-${row.studentId}'),
              initialValue: row.note,
              enabled: !saving && row.status != 'UNMARKED',
              minLines: 1,
              maxLines: 2,
              maxLength: 500,
              decoration: const InputDecoration(
                labelText: 'Ghi chú',
                hintText: 'Ghi chú tùy chọn',
                border: OutlineInputBorder(),
                counterText: '',
              ),
              onChanged: (value) => updateRow(
                row.studentId,
                (current) => current.copyWith(note: value),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _AttendanceDraft {
  const _AttendanceDraft({
    required this.studentId,
    required this.fullName,
    required this.studentCode,
    required this.status,
    required this.note,
  });

  factory _AttendanceDraft.fromRecord(SchoolRecord record) => _AttendanceDraft(
    studentId: record.text('studentId'),
    fullName: record.text('fullName'),
    studentCode: record.text('studentCode'),
    status: _attendanceStatuses.containsKey(record.text('status'))
        ? record.text('status')
        : 'UNMARKED',
    note: record.text('note'),
  );

  final String studentId;
  final String fullName;
  final String studentCode;
  final String status;
  final String note;

  _AttendanceDraft copyWith({String? status, String? note}) => _AttendanceDraft(
    studentId: studentId,
    fullName: fullName,
    studentCode: studentCode,
    status: status ?? this.status,
    note: note ?? this.note,
  );

  bool sameAs(_AttendanceDraft other) =>
      studentId == other.studentId &&
      status == other.status &&
      note == other.note;
}

class _CountChip extends StatelessWidget {
  const _CountChip({required this.label, required this.count});
  final String label;
  final int count;

  @override
  Widget build(BuildContext context) =>
      Chip(label: Text('$label: $count'), visualDensity: VisualDensity.compact);
}

class _LoadError extends StatelessWidget {
  const _LoadError({required this.message, required this.onRetry});
  final String message;
  final Future<void> Function() onRetry;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.all(20),
    child: Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        Text(message, textAlign: TextAlign.center),
        const SizedBox(height: 12),
        OutlinedButton.icon(
          onPressed: onRetry,
          icon: const Icon(Icons.refresh),
          label: const Text('Thử tải lại'),
        ),
      ],
    ),
  );
}

String _formatDate(String value) {
  final date = DateTime.parse(value);
  return '${date.day.toString().padLeft(2, '0')}/${date.month.toString().padLeft(2, '0')}/${date.year}';
}

String _dateString(DateTime value) =>
    '${value.year.toString().padLeft(4, '0')}-${value.month.toString().padLeft(2, '0')}-${value.day.toString().padLeft(2, '0')}';
