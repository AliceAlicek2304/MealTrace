import 'dart:async';
import 'package:flutter/material.dart';
import '../domain/school_models.dart';
import 'school_controller.dart';
import 'school_form_page.dart';
import 'school_forms.dart';
import 'school_widgets.dart';
import '../../../core/presentation/meal_widgets.dart';

class SchoolPage extends StatefulWidget {
  const SchoolPage({
    super.key,
    required this.operation,
    required this.title,
    required this.repository,
    required this.roles,
    required this.onUnauthorized,
    this.contextValues = const {},
    this.embedded = false,
  });
  final SchoolOperation operation;
  final String title;
  final SchoolRepository repository;
  final List<String> roles;
  final Future<void> Function() onUnauthorized;
  final Map<String, Object?> contextValues;
  final bool embedded;
  @override
  State<SchoolPage> createState() => _SchoolPageState();
}

class _AmendmentStatus extends StatelessWidget {
  const _AmendmentStatus(this.summary);
  final SchoolRecord summary;

  @override
  Widget build(BuildContext context) {
    final kitchen = summary.record('kitchenStatus');
    final current = summary.record('current');
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (current != null)
          Text(
            "${summary.text('className')} · Bản ${current.number('version')} · ${current.number('count')} suất",
            style: Theme.of(context).textTheme.titleMedium,
          ),
        if (kitchen != null) ...[
          Text(
            kitchen.flag('isCurrentAcknowledged')
                ? 'Bếp đã tiếp nhận bản hiện hành.'
                : kitchen['lastAcknowledgedAt'] == null
                ? 'Đang chờ bếp tiếp nhận.'
                : 'Đang chờ bếp tiếp nhận lại bản mới.',
          ),
          if (kitchen.flag('isReportApproved'))
            const Text('Báo cáo đã duyệt. Không thể điều chỉnh.')
          else if (kitchen.flag('hasServing'))
            const Text('Đã ghi nhận phục vụ. Không thể điều chỉnh.')
          else if (kitchen.flag('isPreparationLocked'))
            const Text('Bếp đã khóa chế biến. Không thể điều chỉnh.'),
        ],
      ],
    );
  }
}

class _SchoolPageState extends State<SchoolPage> {
  late final SchoolController controller;
  final search = TextEditingController();
  final filters = <String, Object?>{};
  int page = 1;
  Timer? searchDebounce;
  @override
  void initState() {
    super.initState();
    controller = SchoolController(
      widget.repository,
      widget.roles,
      widget.onUnauthorized,
    );
    load();
  }

  @override
  void dispose() {
    searchDebounce?.cancel();
    controller.dispose();
    search.dispose();
    super.dispose();
  }

  Future<void> load() async {
    searchDebounce?.cancel();
    if (widget.operation == SchoolOperation.calendar &&
        filters['code'] == null &&
        widget.contextValues['code'] == null) {
      return;
    }
    await controller.load(widget.operation, widget.contextValues, {
      ...filters,
      'page': page,
      if (widget.operation == SchoolOperation.amendments)
        'q': search.text.trim()
      else
        'search': search.text.trim(),
    });
  }

  Map<String, Object?> contextFor([SchoolRecord? record]) {
    final summary = controller.result?.summary;
    return {
      ...widget.contextValues,
      if (widget.operation == SchoolOperation.calendar && summary != null) ...{
        'from': summary['from'],
        'to': summary['to'],
      },
      ...filters,
      if (summary != null) 'expectedRevision': summary['revision'],
      if (summary != null) 'earliestChangeDate': summary['earliestChangeDate'],
      if (summary?.record('current') != null)
        'baseSettlementId': summary!.record('current')!['id'],
      if (record != null) ...record.fields,
      if (widget.operation == SchoolOperation.portions)
        'dayId': widget.contextValues['dayId'],
      if (record?.text('id').isNotEmpty == true) 'id': record!['id'],
      if ([
            SchoolOperation.workflowDays,
            SchoolOperation.meals,
          ].contains(widget.operation) &&
          record != null)
        'dayId': record['id'],
      if ([
            SchoolOperation.students,
            SchoolOperation.scopedStudents,
          ].contains(widget.operation) &&
          record != null)
        'studentId': record['id'],
      if (widget.operation == SchoolOperation.decisions && record != null)
        'expectedEventId': record['latestEventId'],
      if (widget.operation == SchoolOperation.amendments && record != null)
        'requestId': record['id'],
      if (widget.operation == SchoolOperation.classes && record != null)
        'classId': record['id'],
    };
  }

  Future<void> openForm(
    SchoolOperation operation, [
    SchoolRecord? record,
    Map<String, Object?>? extra,
  ]) async {
    if (!canExecute(operation, widget.roles)) return;
    final done = await Navigator.push<bool>(
      context,
      MaterialPageRoute(
        builder: (_) => SchoolFormPage(
          form: schoolForms[operation]!,
          controller: controller,
          contextValues: {
            ...contextFor(record),
            ...?extra,
            if (operation == SchoolOperation.linkParent) 'fullName': '',
            if (operation == SchoolOperation.linkParent) 'phoneNumber': '',
            if (operation == SchoolOperation.changeEnrollment)
              'effectiveDate':
                  controller.result?.summary['earliestChangeDate'] ??
                  schoolToday(),
            if (operation == SchoolOperation.calendarDay)
              'mode': record?.flag('isOpen') == true ? 'OPEN' : 'CLOSED',
            if (operation == SchoolOperation.calendarDay)
              'mealTypes': record?.values('mealTypes').isNotEmpty == true
                  ? record!.values('mealTypes')
                  : controller.result?.summary.values('mealTypes') ?? ['Lunch'],
          },
        ),
      ),
    );
    if (done == true && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(switch (operation) {
            SchoolOperation.settle =>
              'Đã chốt suất. Bếp và giáo viên có thể xem bản chốt.',
            SchoolOperation.reviewAmendment =>
              'Đã xử lý yêu cầu. Khi số suất thay đổi, bếp cần tiếp nhận lại.',
            _ => 'Đã lưu thành công.',
          }),
        ),
      );
      await load();
    }
  }

  Future<void> openPage(
    SchoolOperation operation,
    String title, [
    SchoolRecord? record,
    Map<String, Object?>? extra,
  ]) async {
    await Navigator.push<void>(
      context,
      MaterialPageRoute(
        builder: (_) => SchoolPage(
          operation: operation,
          title: title,
          repository: widget.repository,
          roles: widget.roles,
          onUnauthorized: widget.onUnauthorized,
          contextValues: {...contextFor(record), ...?extra},
        ),
      ),
    );
    if (mounted) await load();
  }

  Future<void> nextYear(SchoolRecord record) async {
    try {
      final result = await controller.execute(
        SchoolOperation.nextYear,
        context: {'code': record['code']},
      );
      if (!mounted) return;
      if (result.summary.flag('isConfigured')) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Năm học tiếp theo đã thiết lập.')),
        );
        return;
      }
      await openForm(SchoolOperation.saveYear, result.summary);
    } on SchoolFailure catch (failure) {
      if (mounted) {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(failure.message)));
      }
    }
  }

  List<({String title, VoidCallback run})> recordActions(SchoolRecord record) {
    final actions = <({String title, VoidCallback run})>[];
    void edit(SchoolOperation operation, String label, {bool enabled = true}) {
      if (enabled && canExecute(operation, widget.roles)) {
        actions.add((title: label, run: () => openForm(operation, record)));
      }
    }

    void read(
      SchoolOperation operation,
      String label, {
      Map<String, Object?>? extra,
    }) {
      if (canExecute(operation, widget.roles)) {
        actions.add((
          title: label,
          run: () => openPage(operation, label, record, extra),
        ));
      }
    }

    switch (widget.operation) {
      case SchoolOperation.parentLinks:
        edit(
          SchoolOperation.cancelParentLink,
          'Hủy yêu cầu',
          enabled: record.text('status') == 'PENDING',
        );
      case SchoolOperation.reviewableParentLinks:
        edit(
          SchoolOperation.revokeParentLink,
          'Thu hồi liên kết sai',
          enabled: record.text('status') == 'APPROVED',
        );
        edit(
          SchoolOperation.reviewParentLink,
          'Duyệt / từ chối',
          enabled: record.text('status') == 'PENDING',
        );
      case SchoolOperation.users:
        read(SchoolOperation.userDetail, 'Chi tiết tài khoản');
        edit(SchoolOperation.updateUser, 'Sửa tài khoản');
        edit(SchoolOperation.resetPassword, 'Đặt lại mật khẩu');
      case SchoolOperation.classes:
        read(
          SchoolOperation.students,
          'Trẻ trong lớp',
          extra: {'classId': record['id']},
        );
        edit(SchoolOperation.editClass, 'Sửa lớp');
      case SchoolOperation.students || SchoolOperation.scopedStudents:
        edit(SchoolOperation.editStudent, 'Sửa hồ sơ');
        edit(
          SchoolOperation.changeEnrollment,
          'Ghi danh / chuyển lớp / ngừng học',
        );
        read(SchoolOperation.enrollments, 'Lịch sử ghi danh');
        edit(SchoolOperation.linkParent, 'Liên kết phụ huynh');
      case SchoolOperation.yearConfiguration:
        if (record.text('startDate').isEmpty) {
          edit(SchoolOperation.saveYear, 'Thiết lập ngày');
        } else {
          actions.add((
            title: 'Tạo năm tiếp theo',
            run: () => nextYear(record),
          ));
        }
      case SchoolOperation.absences:
        final active =
            record['cancelledAt'] == null &&
            record.text('toDate').compareTo(schoolToday()) >= 0;
        edit(
          SchoolOperation.replaceAbsence,
          'Sửa khoảng ngày',
          enabled: active,
        );
        edit(SchoolOperation.cancelAbsence, 'Hủy / ăn lại', enabled: active);
      case SchoolOperation.workflowDays:
        read(
          SchoolOperation.portions,
          '${displayValue(record.text('mealType'))} · ${displayValue(record['date'])}',
        );
        if (widget.roles.contains('TEACHER') &&
            !widget.roles.contains('ADMIN') &&
            record.flag('isSettled') &&
            !record.flag('isCancelled')) {
          read(SchoolOperation.portions, 'Tạo yêu cầu điều chỉnh');
        }
      case SchoolOperation.portions:
        read(
          SchoolOperation.amendments,
          'Lịch sử điều chỉnh',
          extra: {'classId': record['classId']},
        );
        if (widget.roles.contains('TEACHER') &&
            !widget.roles.contains('ADMIN') &&
            controller.result?.summary.flag('isSettled') == true &&
            controller.result?.summary.flag('isCancelled') != true) {
          read(
            SchoolOperation.amendments,
            'Tạo yêu cầu điều chỉnh',
            extra: {'classId': record['classId']},
          );
        }
      case SchoolOperation.decisions:
        final summary = controller.result?.summary;
        final cutoff = DateTime.tryParse(summary?.text('cutoffAt') ?? '');
        edit(
          SchoolOperation.recordException,
          'Sửa dự kiến suất',
          enabled:
              summary?.flag('canEdit') == true &&
              cutoff != null &&
              DateTime.now().isBefore(cutoff),
        );
        read(SchoolOperation.exceptionHistory, 'Lịch sử nguồn suất');
      case SchoolOperation.amendments:
        read(SchoolOperation.amendmentDetail, 'Đối chiếu bản trước / sau');
        edit(
          SchoolOperation.reviewAmendment,
          'Duyệt / từ chối',
          enabled:
              record.text('status') == 'PENDING' &&
              record['baseSettlementId'] ==
                  controller.result?.summary.record('current')?['id'],
        );
      case SchoolOperation.calendar:
        edit(
          SchoolOperation.calendarDay,
          'Sửa ngày ăn',
          enabled: !record.flag('locked'),
        );
      case SchoolOperation.meals:
        read(SchoolOperation.mealDetail, 'Hồ sơ ngày ăn');
      default:
        break;
    }
    return actions;
  }

  List<SchoolOperation> get createActions => switch (widget.operation) {
    SchoolOperation.parentLinks => [SchoolOperation.createParentLink],
    SchoolOperation.users => [SchoolOperation.createUser],
    SchoolOperation.classes => [SchoolOperation.createClass],
    SchoolOperation.students ||
    SchoolOperation.scopedStudents => [SchoolOperation.createStudent],
    SchoolOperation.yearConfiguration => [SchoolOperation.saveYear],
    SchoolOperation.absences => [SchoolOperation.reportAbsence],
    SchoolOperation.workflowDays => [SchoolOperation.createMealDay],
    SchoolOperation.calendar =>
      controller.result == null
          ? []
          : [SchoolOperation.schedule, SchoolOperation.previewSessions],
    SchoolOperation.amendments =>
      controller.result?.summary.flag('canRequest') == true
          ? [SchoolOperation.requestAmendment]
          : [],
    _ => [],
  };

  List<SchoolField> get filterFields => switch (widget.operation) {
    SchoolOperation.parentLinks || SchoolOperation.reviewableParentLinks => [
      const SchoolField(
        'status',
        'Trạng thái',
        kind: FieldKind.choice,
        required: false,
        options: {
          'PENDING': 'Chờ duyệt',
          'APPROVED': 'Đã duyệt',
          'REJECTED': 'Từ chối',
          'CANCELLED': 'Đã hủy',
          'REVOKED': 'Đã thu hồi',
        },
      ),
    ],
    SchoolOperation.users => [
      const SchoolField(
        'role',
        'Vai trò',
        kind: FieldKind.choice,
        required: false,
        options: roleLabels,
      ),
      const SchoolField(
        'classId',
        'Lớp giáo viên',
        kind: FieldKind.reference,
        required: false,
        reference: SchoolOperation.assignedClasses,
      ),
    ],
    SchoolOperation.students || SchoolOperation.scopedStudents => [
      const SchoolField(
        'classId',
        'Lớp',
        kind: FieldKind.reference,
        required: false,
        reference: SchoolOperation.assignedClasses,
      ),
      const SchoolField(
        'status',
        'Trạng thái',
        kind: FieldKind.choice,
        required: false,
        options: {'ACTIVE': 'Đang học', 'INACTIVE': 'Chưa học / đã ngừng'},
      ),
      const SchoolField(
        'parentStatus',
        'Phụ huynh',
        kind: FieldKind.choice,
        required: false,
        options: {'LINKED': 'Đã liên kết', 'UNLINKED': 'Chưa liên kết'},
      ),
    ],
    SchoolOperation.absences => [
      const SchoolField(
        'studentId',
        'Trẻ',
        kind: FieldKind.reference,
        required: false,
        reference: SchoolOperation.children,
      ),
      const SchoolField(
        'status',
        'Trạng thái',
        kind: FieldKind.choice,
        required: false,
        options: {
          'ACTIVE': 'Đang hiệu lực',
          'UPCOMING': 'Sắp áp dụng',
          'EXPIRED': 'Đã hết hạn',
          'CANCELLED': 'Đã hủy / thay thế',
        },
      ),
    ],
    SchoolOperation.workflowDays => [
      const SchoolField(
        'date',
        'Ngày ăn',
        kind: FieldKind.date,
        required: false,
      ),
    ],
    SchoolOperation.meals => [
      const SchoolField(
        'date',
        'Ngày ăn',
        kind: FieldKind.date,
        required: false,
      ),
      const SchoolField(
        'status',
        'Trạng thái',
        kind: FieldKind.choice,
        required: false,
        options: {
          'SETTLED': 'Đã chốt',
          'PENDING': 'Chưa chốt',
          'CANCELLED': 'Đã hủy',
          'REVOKED': 'Đã thu hồi',
        },
      ),
    ],
    SchoolOperation.decisions => [
      const SchoolField(
        'classId',
        'Lớp',
        kind: FieldKind.reference,
        required: false,
        reference: SchoolOperation.assignedClasses,
      ),
    ],
    SchoolOperation.calendar => [
      const SchoolField('from', 'Từ ngày', kind: FieldKind.date),
      const SchoolField('to', 'Đến ngày', kind: FieldKind.date),
    ],
    _ => [],
  };

  Widget filter(SchoolField field) {
    if (field.kind == FieldKind.choice) {
      return DropdownButtonFormField<String>(
        key: ValueKey('${field.key}:${filters[field.key]}'),
        initialValue: filters[field.key] as String?,
        isExpanded: true,
        decoration: InputDecoration(labelText: field.label),
        items: [
          const DropdownMenuItem(value: '', child: Text('Tất cả')),
          ...field.options.entries.map(
            (x) => DropdownMenuItem(value: x.key, child: Text(x.value)),
          ),
        ],
        onChanged: controller.loading
            ? null
            : (value) => setState(() => filters[field.key] = value),
      );
    }
    if (field.kind == FieldKind.reference) {
      return OutlinedButton.icon(
        onPressed: controller.loading
            ? null
            : () async {
                final values = await Navigator.push<List<String>>(
                  context,
                  MaterialPageRoute(
                    builder: (_) => ReferencePicker(
                      field: field,
                      controller: controller,
                      contextValues: const {},
                      selected: filters[field.key] == null
                          ? []
                          : [filters[field.key].toString()],
                    ),
                  ),
                );
                if (values != null && mounted) {
                  setState(
                    () => filters[field.key] = values.isEmpty
                        ? null
                        : values.first,
                  );
                }
              },
        icon: const Icon(Icons.filter_alt_outlined),
        label: Text(
          '${field.label} · ${filters[field.key] == null ? 'Tất cả' : 'Đã chọn'}',
        ),
      );
    }
    return OutlinedButton.icon(
      onPressed: controller.loading
          ? null
          : () async {
              final date = await showDatePicker(
                context: context,
                initialDate:
                    DateTime.tryParse(filters[field.key]?.toString() ?? '') ??
                    DateTime.now(),
                firstDate: DateTime(2000),
                lastDate: DateTime(2100),
              );
              if (date != null && mounted) {
                setState(
                  () => filters[field.key] =
                      '${date.year}-${date.month.toString().padLeft(2, '0')}-${date.day.toString().padLeft(2, '0')}',
                );
              }
            },
      icon: const Icon(Icons.calendar_month),
      label: Text('${field.label}: ${displayValue(filters[field.key])}'),
    );
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: controller,
    builder: (context, _) {
      final result = controller.result;
      final summary = result?.summary;
      final availableActions = createActions
          .where((op) => canExecute(op, widget.roles))
          .toList();
      final paged = [
        SchoolOperation.parentLinks,
        SchoolOperation.reviewableParentLinks,
        SchoolOperation.users,
        SchoolOperation.classes,
        SchoolOperation.students,
        SchoolOperation.scopedStudents,
        SchoolOperation.absences,
        SchoolOperation.workflowDays,
        SchoolOperation.decisions,
        SchoolOperation.exceptionHistory,
        SchoolOperation.amendments,
        SchoolOperation.meals,
      ].contains(widget.operation);
      final pageSize =
          summary?.number(
            'pageSize',
            widget.operation == SchoolOperation.classes ||
                    widget.operation == SchoolOperation.students ||
                    widget.operation == SchoolOperation.scopedStudents
                ? 20
                : 25,
          ) ??
          25;
      return Scaffold(
        floatingActionButton: availableActions.length == 1
            ? FloatingActionButton.extended(
                onPressed: controller.loading
                    ? null
                    : () => openForm(availableActions.single),
                icon: const Icon(Icons.add),
                label: Text(schoolForms[availableActions.single]!.title),
              )
            : null,
        appBar: AppBar(
          automaticallyImplyLeading: !widget.embedded,
          title: Text(widget.title),
          actions: [
            IconButton(
              tooltip: 'Tải lại',
              onPressed: controller.loading ? null : load,
              icon: const Icon(Icons.refresh),
            ),
          ],
        ),
        body: SafeArea(
          child: RefreshIndicator(
            onRefresh: load,
            child: ListView(
              keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
              padding: EdgeInsets.fromLTRB(
                16,
                16,
                16,
                availableActions.length == 1 ? 96 : 16,
              ),
              children: [
                if (paged &&
                        ![
                          SchoolOperation.parentLinks,
                          SchoolOperation.reviewableParentLinks,
                          SchoolOperation.exceptionHistory,
                          SchoolOperation.workflowDays,
                        ].contains(widget.operation) ||
                    widget.operation == SchoolOperation.yearConfiguration)
                  Padding(
                    padding: const EdgeInsets.only(bottom: 12),
                    child: TextField(
                      controller: search,
                      textInputAction: TextInputAction.search,
                      decoration: InputDecoration(
                        hintText: 'Tìm trong ${widget.title.toLowerCase()}',
                        prefixIcon: const Icon(Icons.search),
                        suffixIcon: IconButton(
                          tooltip: 'Xóa tìm kiếm',
                          icon: const Icon(Icons.close),
                          onPressed: () {
                            searchDebounce?.cancel();
                            search.clear();
                            page = 1;
                            load();
                          },
                        ),
                      ),
                      onChanged: (_) {
                        searchDebounce?.cancel();
                        searchDebounce = Timer(
                          const Duration(milliseconds: 350),
                          () {
                            if (!mounted) return;
                            page = 1;
                            load();
                          },
                        );
                      },
                      onSubmitted: (_) {
                        searchDebounce?.cancel();
                        FocusScope.of(context).unfocus();
                        page = 1;
                        load();
                      },
                    ),
                  ),
                if (widget.operation == SchoolOperation.calendar)
                  Padding(
                    padding: const EdgeInsets.only(bottom: 16),
                    child: FilledButton.tonalIcon(
                      onPressed: () async {
                        final selected = await Navigator.push<List<String>>(
                          context,
                          MaterialPageRoute(
                            builder: (_) => ReferencePicker(
                              field: const SchoolField(
                                'code',
                                'Năm học',
                                kind: FieldKind.reference,
                                reference: SchoolOperation.years,
                              ),
                              controller: controller,
                              contextValues: const {},
                              selected: filters['code'] == null
                                  ? []
                                  : [filters['code'].toString()],
                            ),
                          ),
                        );
                        if (selected?.isNotEmpty == true && mounted) {
                          setState(() {
                            filters['code'] = selected!.first;
                            filters.remove('from');
                            filters.remove('to');
                            page = 1;
                          });
                          await load();
                        }
                      },
                      icon: const Icon(Icons.school),
                      label: Text(
                        'Năm học: ${filters['code'] ?? 'Chọn năm học'}',
                      ),
                    ),
                  ),
                if (filterFields.isNotEmpty)
                  Card(
                    child: ExpansionTile(
                      title: Text(
                        'Bộ lọc${filters.entries.where((x) => x.key != 'code' && x.value != null && x.value != '').isNotEmpty ? ' · đang áp dụng' : ''}',
                      ),
                      childrenPadding: const EdgeInsets.all(16),
                      children: [
                        for (final field in filterFields)
                          Padding(
                            padding: const EdgeInsets.only(top: 12),
                            child: filter(field),
                          ),
                        const SizedBox(height: 12),
                        MealActions(
                          actions: [
                            MealAction(
                              'Áp dụng',
                              controller.loading
                                  ? null
                                  : () {
                                      page = 1;
                                      load();
                                    },
                              primary: true,
                            ),
                            MealAction(
                              'Bỏ lọc',
                              controller.loading
                                  ? null
                                  : () {
                                      setState(() {
                                        final code = filters['code'];
                                        filters.clear();
                                        if (code != null) {
                                          filters['code'] = code;
                                        }
                                        search.clear();
                                        page = 1;
                                      });
                                      load();
                                    },
                            ),
                          ],
                        ),
                      ],
                    ),
                  ),
                if (availableActions.length > 1)
                  MealActions(
                    actions: [
                      for (final operation in availableActions)
                        MealAction(
                          schoolForms[operation]!.title,
                          controller.loading
                              ? null
                              : () => openForm(
                                  operation,
                                  null,
                                  widget.operation == SchoolOperation.calendar
                                      ? {
                                          'weekdays':
                                              summary
                                                      ?.values('weekdays')
                                                      .isNotEmpty ==
                                                  true
                                              ? summary!.values('weekdays')
                                              : ['1', '2', '3', '4', '5'],
                                          'mealTypes':
                                              summary
                                                      ?.values('mealTypes')
                                                      .isNotEmpty ==
                                                  true
                                              ? summary!.values('mealTypes')
                                              : ['Lunch'],
                                        }
                                      : null,
                                ),
                          primary: true,
                        ),
                    ],
                  ),
                if (widget.operation == SchoolOperation.amendments &&
                    summary != null)
                  _AmendmentStatus(summary),
                if (widget.operation == SchoolOperation.portions &&
                    summary != null &&
                    !summary.flag('isCancelled'))
                  PublishedMenuInfo(summary),
                if (widget.operation == SchoolOperation.portions &&
                    summary != null)
                  MealActions(
                    actions: [
                      if (canExecute(SchoolOperation.decisions, widget.roles))
                        MealAction(
                          'Nguồn trước điều chỉnh',
                          () => openPage(
                            SchoolOperation.decisions,
                            'Nguồn trước điều chỉnh',
                          ),
                        ),
                      if (!summary.flag('isSettled') &&
                          !summary.flag('isCancelled') &&
                          canExecute(SchoolOperation.settle, widget.roles))
                        MealAction(
                          'Chốt suất',
                          () => openForm(SchoolOperation.settle),
                          primary: true,
                        ),
                    ],
                  ),
                if (widget.operation == SchoolOperation.calendar &&
                    summary != null)
                  TextButton(
                    onPressed: () => openPage(
                      SchoolOperation.calendarHistory,
                      'Lịch sử lịch bữa ăn',
                    ),
                    child: const Text('Lịch sử lịch bữa ăn'),
                  ),
                if (controller.loading)
                  const Padding(
                    padding: EdgeInsets.all(24),
                    child: Center(child: CircularProgressIndicator()),
                  ),
                if (controller.error != null)
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.all(20),
                      child: Column(
                        children: [
                          Text(controller.error!),
                          TextButton(
                            onPressed: load,
                            child: const Text('Thử lại'),
                          ),
                        ],
                      ),
                    ),
                  ),
                if (summary != null &&
                    ![
                      SchoolOperation.users,
                      SchoolOperation.students,
                      SchoolOperation.scopedStudents,
                      SchoolOperation.classes,
                      SchoolOperation.absences,
                      SchoolOperation.workflowDays,
                      SchoolOperation.meals,
                    ].contains(widget.operation))
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.all(16),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Text(
                            summary.title,
                            style: Theme.of(context).textTheme.titleMedium,
                          ),
                          const SizedBox(height: 12),
                          RecordDetails(record: summary, compact: true),
                        ],
                      ),
                    ),
                  ),
                if (!controller.loading &&
                    result != null &&
                    result.records.isEmpty &&
                    (paged || widget.operation == SchoolOperation.children))
                  MealEmpty(
                    widget.operation == SchoolOperation.children
                        ? 'Tài khoản chưa được liên kết với trẻ. Mở Chức năng → Liên kết trẻ để gửi yêu cầu cho nhà trường.'
                        : 'Không có dữ liệu phù hợp.',
                  ),
                for (final record
                    in (widget.operation == SchoolOperation.yearConfiguration
                            ? result?.records.where(
                                (row) => row.title.contains(search.text.trim()),
                              )
                            : result?.records) ??
                        <SchoolRecord>[])
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.all(16),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Row(
                            children: [
                              MealIcon(switch (widget.operation) {
                                SchoolOperation.students ||
                                SchoolOperation.scopedStudents ||
                                SchoolOperation.children =>
                                  Icons.child_care_outlined,
                                SchoolOperation.classes =>
                                  Icons.school_outlined,
                                SchoolOperation.users =>
                                  Icons.person_outline_rounded,
                                SchoolOperation.workflowDays ||
                                SchoolOperation.meals ||
                                SchoolOperation.portions =>
                                  Icons.restaurant_outlined,
                                _ => Icons.assignment_outlined,
                              }, size: 40),
                              const SizedBox(width: 12),
                              Expanded(
                                child: Text(
                                  schoolRecordTitle(record),
                                  style: Theme.of(
                                    context,
                                  ).textTheme.titleMedium,
                                ),
                              ),
                              if (recordActions(record).isNotEmpty)
                                PopupMenuButton<int>(
                                  tooltip: 'Thao tác',
                                  onSelected: (index) =>
                                      recordActions(record)[index].run(),
                                  itemBuilder: (_) => [
                                    for (final (index, action) in recordActions(
                                      record,
                                    ).indexed)
                                      PopupMenuItem(
                                        value: index,
                                        child: Text(action.title),
                                      ),
                                  ],
                                ),
                            ],
                          ),
                          const SizedBox(height: 12),
                          RecordDetails(record: record, compact: true),
                          if (widget.operation == SchoolOperation.portions &&
                              record.flag('isSettled'))
                            Text(
                              "Gốc ${record.number('originalCount')} → ${record.number('count')} suất · Bản ${record.number('version')}",
                            ),
                          if (widget.operation ==
                                  SchoolOperation.workflowDays &&
                              record.number('pendingAmendmentCount') > 0)
                            Text(
                              "${record.number('pendingAmendmentCount')} yêu cầu chờ duyệt",
                            ),
                        ],
                      ),
                    ),
                  ),
                if (paged && result != null)
                  Row(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      IconButton(
                        tooltip: 'Trang trước',
                        onPressed: page > 1 && !controller.loading
                            ? () {
                                page--;
                                load();
                              }
                            : null,
                        icon: const Icon(Icons.chevron_left),
                      ),
                      Flexible(
                        child: Text(
                          'Trang $page / ${(result.total / pageSize).ceil().clamp(1, 999999)} · ${result.total} mục',
                        ),
                      ),
                      IconButton(
                        tooltip: 'Trang sau',
                        onPressed:
                            page * pageSize < result.total &&
                                !controller.loading
                            ? () {
                                page++;
                                load();
                              }
                            : null,
                        icon: const Icon(Icons.chevron_right),
                      ),
                    ],
                  ),
                const SizedBox(height: 24),
              ],
            ),
          ),
        ),
      );
    },
  );
}
