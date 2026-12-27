import 'package:flutter/material.dart';
import '../domain/school_models.dart';
import 'school_controller.dart';
import 'preparation_review.dart';
import '../../../core/presentation/meal_widgets.dart';
import 'school_widgets.dart';
import 'kitchen_settlement_week.dart';
import 'kitchen_workflow_widgets.dart'
    show mealName, shortDate, submitKitchenAction, workflowNotice;

class KitchenSettlementsPage extends StatefulWidget {
  const KitchenSettlementsPage({
    super.key,
    this.today = schoolToday,
    required this.repository,
    required this.roles,
    required this.onUnauthorized,
  });
  final String Function() today;
  final SchoolRepository repository;
  final List<String> roles;
  final Future<void> Function() onUnauthorized;
  @override
  State<KitchenSettlementsPage> createState() => _KitchenSettlementsPageState();
}

class _KitchenSettlementsPageState extends State<KitchenSettlementsPage> {
  late final SchoolController controller;
  late KitchenSettlementWeek week;
  late Future<List<KitchenMeal>> meals;
  String? selectedDate;
  String? selectedMeal;
  ReceptionStatus? selectedStatus;

  @override
  void initState() {
    super.initState();
    controller = SchoolController(
      widget.repository,
      widget.roles,
      widget.onUnauthorized,
    );
    week = KitchenSettlementWeek(widget.today());
    meals = week.load(controller);
  }

  Future<void> reload() async {
    final request = week.load(controller);
    setState(() {
      meals = request;
    });
    try {
      await request;
    } on SchoolFailure {
      // The FutureBuilder shows the error and retry action.
    }
  }

  void changeWeek(String date, {bool selectDay = false}) {
    week = KitchenSettlementWeek(date);
    selectedDate = selectDay ? date : null;
    reload();
  }

  Future<void> pickDate() async {
    final date = await showDatePicker(
      context: context,
      initialDate: DateTime.parse(selectedDate ?? week.dates.first),
      firstDate: DateTime(1999, 12, 27),
      lastDate: DateTime(2101, 1, 2),
    );
    if (date != null && mounted) {
      changeWeek(date.toIso8601String().substring(0, 10), selectDay: true);
    }
  }

  @override
  void dispose() {
    controller.dispose();
    super.dispose();
  }

  Future<void> open(SchoolRecord day) async {
    await Navigator.push<void>(
      context,
      MaterialPageRoute(
        builder: (_) => KitchenSettlementDetailPage(
          repository: widget.repository,
          roles: widget.roles,
          onUnauthorized: widget.onUnauthorized,
          day: day,
          today: widget.today,
        ),
      ),
    );
    if (mounted) await reload();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Tiếp nhận suất ăn'),
        actions: [
          IconButton(
            tooltip: 'Tải lại',
            onPressed: reload,
            icon: const Icon(Icons.refresh),
          ),
        ],
      ),
      body: SafeArea(
        child: RefreshIndicator(
          onRefresh: reload,
          child: FutureBuilder<List<KitchenMeal>>(
            future: meals,
            builder: (context, snapshot) {
              final today = widget.today();
              final loading = snapshot.connectionState != ConnectionState.done;
              final rows = loading
                  ? <KitchenMeal>[]
                  : snapshot.data ?? <KitchenMeal>[];
              final names = {for (final row in rows) row.name, ?selectedMeal};
              final visible = rows.where(
                (row) =>
                    (selectedMeal == null || selectedMeal == row.name) &&
                    (selectedStatus == null || selectedStatus == row.status),
              );
              final filtered =
                  selectedDate != null ||
                  selectedMeal != null ||
                  selectedStatus != null;
              return ListView(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.fromLTRB(12, 4, 12, 24),
                children: [
                  Row(
                    children: [
                      IconButton(
                        tooltip: 'Tuần trước',
                        onPressed: week.monday.year <= 1999
                            ? null
                            : () => changeWeek(week.dayAt(-7)),
                        icon: const Icon(Icons.chevron_left),
                      ),
                      Expanded(
                        child: TextButton(
                          onPressed: pickDate,
                          child: Text(
                            '${shortDate(week.dates.first)} – ${shortDate(week.dates.last)}',
                            textAlign: TextAlign.center,
                          ),
                        ),
                      ),
                      IconButton(
                        tooltip: 'Tuần sau',
                        onPressed: week.dayAt(7).compareTo('2100-12-31') > 0
                            ? null
                            : () => changeWeek(week.dayAt(7)),
                        icon: const Icon(Icons.chevron_right),
                      ),
                    ],
                  ),
                  Row(
                    children: [
                      for (final (index, date) in week.dates.indexed)
                        Expanded(child: _dayButton(index, date, today)),
                    ],
                  ),
                  Wrap(
                    spacing: 10,
                    runSpacing: 4,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    children: [
                      _filter<String>(
                        'Tất cả bữa',
                        selectedMeal,
                        {for (final name in names) name: name},
                        (value) => setState(() => selectedMeal = value),
                      ),
                      _filter<ReceptionStatus>(
                        'Trạng thái',
                        selectedStatus,
                        {
                          for (final status in ReceptionStatus.values)
                            if (status != ReceptionStatus.unavailable ||
                                rows.any((r) => r.status == status) ||
                                selectedStatus == status)
                              status: status.label,
                        },
                        (value) => setState(() => selectedStatus = value),
                      ),
                      if (!week.dates.contains(today))
                        TextButton(
                          onPressed: () => changeWeek(today),
                          child: const Text('Tuần này'),
                        ),
                      if (filtered)
                        TextButton(
                          onPressed: () => setState(() {
                            selectedDate = null;
                            selectedMeal = null;
                            selectedStatus = null;
                          }),
                          child: const Text('Xóa lọc'),
                        ),
                    ],
                  ),
                  if (controller.allows(SchoolOperation.acknowledgeKitchen))
                    Text(
                      'Chỉ tiếp nhận bữa đã chốt hôm nay (giờ Việt Nam).',
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  if (loading)
                    const LinearProgressIndicator()
                  else if (snapshot.hasError) ...[
                    Text(
                      snapshot.error is SchoolFailure
                          ? (snapshot.error as SchoolFailure).message
                          : 'Không tải được lịch tuần.',
                    ),
                    TextButton(onPressed: reload, child: const Text('Thử lại')),
                  ] else ...[
                    if (rows.any(
                      (row) => row.status == ReceptionStatus.unavailable,
                    ))
                      TextButton.icon(
                        onPressed: reload,
                        icon: const Icon(Icons.refresh),
                        label: const Text('Thiếu bản chốt. Thử tải lại'),
                      ),
                    for (final (index, date) in week.dates.indexed)
                      if (selectedDate == null || date == selectedDate)
                        ..._group(
                          index,
                          date,
                          today,
                          visible.where((row) => row.date == date).toList(),
                        ),
                  ],
                ],
              );
            },
          ),
        ),
      ),
    );
  }

  Widget _dayButton(int index, String date, String today) {
    final selected = date == selectedDate;
    final colors = Theme.of(context).colorScheme;
    return Semantics(
      selected: selected,
      child: TextButton(
        style: TextButton.styleFrom(
          minimumSize: const Size(0, 52),
          padding: EdgeInsets.zero,
          foregroundColor: selected ? colors.onPrimary : null,
          backgroundColor: selected
              ? colors.primary
              : date == today
              ? colors.secondaryContainer
              : null,
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(12),
          ),
        ),
        onPressed: () => setState(() => selectedDate = selected ? null : date),
        child: Text(
          "${index == 6 ? 'CN' : 'T${index + 2}'}\n${date.substring(8)}",
          textAlign: TextAlign.center,
        ),
      ),
    );
  }

  Widget _filter<T extends Object>(
    String label,
    T? value,
    Map<T, String> options,
    ValueChanged<T?> onChanged,
  ) => DropdownButton<T>(
    borderRadius: BorderRadius.circular(16),
    padding: const EdgeInsets.symmetric(horizontal: 4),
    style: Theme.of(context).textTheme.titleSmall,
    icon: const Icon(Icons.expand_more, size: 20),
    underline: const SizedBox.shrink(),
    value: value,
    onChanged: onChanged,
    items: [
      DropdownMenuItem<T>(child: Text(label)),
      for (final entry in options.entries)
        DropdownMenuItem<T>(value: entry.key, child: Text(entry.value)),
    ],
  );

  List<Widget> _group(
    int index,
    String date,
    String today,
    List<KitchenMeal> rows,
  ) {
    final weekday = index == 6 ? 'Chủ nhật' : 'Thứ ${index + 2}';
    final isToday = date == today;
    return [
      Padding(
        padding: const EdgeInsets.fromLTRB(4, 18, 4, 4),
        child: Text(
          "${isToday ? 'Hôm nay' : weekday} · ${shortDate(date)}",
          style: Theme.of(context).textTheme.titleSmall?.copyWith(
            color: isToday ? Theme.of(context).colorScheme.primary : null,
          ),
        ),
      ),
      if (rows.isEmpty)
        Text(
          selectedMeal == null && selectedStatus == null
              ? 'Không có bữa ăn'
              : 'Không có bữa phù hợp',
          style: Theme.of(context).textTheme.bodySmall,
        ),
      for (final row in rows)
        Card(
          child: ListTile(
            leading: switch (row.status) {
              ReceptionStatus.received => const MealIcon(
                Icons.check_circle_outline,
                color: MealColors.green,
                background: MealColors.mint,
                size: 36,
              ),
              ReceptionStatus.waiting when isToday => const MealIcon(
                Icons.restaurant_outlined,
                size: 36,
              ),
              ReceptionStatus.unavailable => const MealIcon(
                Icons.sync_problem,
                background: MealColors.peach,
                size: 36,
              ),
              _ => const MealIcon(
                Icons.schedule,
                color: MealColors.muted,
                background: MealColors.background,
                size: 36,
              ),
            },
            title: Text(
              row.settlement == null
                  ? row.name
                  : "${row.name} · ${row.settlement!.number('appliedPortions')} suất",
              style: Theme.of(context).textTheme.titleMedium,
            ),
            subtitle: Text(
              [
                row.status.label,
                if (row.settlement?.flag('isPreparationLocked') == true)
                  'Đã khóa chế biến',
                if ((row.settlement?.number('pendingAmendmentCount') ?? 0) > 0)
                  "${row.settlement!.number('pendingAmendmentCount')} yêu cầu chờ duyệt",
                if (row.settlement != null && !isToday) 'Chỉ xem',
                if (row.settlement != null &&
                    row.settlement!.number('originalPortions') !=
                        row.settlement!.number('appliedPortions'))
                  "Gốc ${row.settlement!.number('originalPortions')} suất",
              ].join(' · '),
            ),
            trailing: row.settlement == null
                ? null
                : const Icon(Icons.chevron_right),
            onTap: row.settlement == null ? null : () => open(row.settlement!),
          ),
        ),
    ];
  }
}

class KitchenSettlementDetailPage extends StatefulWidget {
  const KitchenSettlementDetailPage({
    super.key,
    this.today = schoolToday,
    required this.repository,
    required this.roles,
    required this.onUnauthorized,
    required this.day,
  });
  final SchoolRepository repository;
  final List<String> roles;
  final Future<void> Function() onUnauthorized;
  final SchoolRecord day;
  final String Function() today;
  @override
  State<KitchenSettlementDetailPage> createState() =>
      _KitchenSettlementDetailPageState();
}

class _KitchenSettlementDetailPageState
    extends State<KitchenSettlementDetailPage> {
  late final SchoolController controller;
  final note = TextEditingController();
  SchoolRecord? detail;
  List<SchoolRecord> history = [];
  bool loading = true, saving = false, reviewed = false;
  String? error;
  Map<String, Object?> get selected => {'id': widget.day.text('mealDayId')};
  bool get canAcknowledge =>
      controller.allows(SchoolOperation.acknowledgeKitchen) &&
      widget.day.text('date') == widget.today() &&
      detail?.text('date') == widget.day.text('date');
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
    note.dispose();
    controller.dispose();
    super.dispose();
  }

  Future<void> load() async {
    setState(() {
      loading = true;
      reviewed = false;
      detail = null;
      error = null;
      history = [];
    });
    try {
      final responses = await Future.wait([
        controller.execute(SchoolOperation.kitchenDiff, context: selected),
        controller.execute(SchoolOperation.kitchenHistory, context: selected),
      ]);
      if (mounted) {
        setState(() {
          detail = responses[0].summary;
          history = responses[1].records;
        });
      }
    } on SchoolFailure catch (failure) {
      if (mounted) setState(() => error = failure.message);
    } finally {
      if (mounted) setState(() => loading = false);
    }
  }

  Future<void> acknowledge() async {
    if (!canAcknowledge) {
      setState(() => reviewed = false);
      return;
    }
    if (saving ||
        loading ||
        !reviewed ||
        detail == null ||
        detail!.text('snapshotToken').isEmpty ||
        detail!.flag('isAcknowledged')) {
      return;
    }
    FocusScope.of(context).unfocus();
    final token = detail!.text('snapshotToken');
    setState(() => saving = true);
    try {
      await controller.execute(
        SchoolOperation.acknowledgeKitchen,
        context: selected,
        input: {
          'snapshotToken': token,
          'note': note.text.trim().isEmpty ? null : note.text.trim(),
        },
      );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Đã xác nhận tiếp nhận bản suất hiện hành.'),
        ),
      );
      note.clear();
      await load();
    } on SchoolFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(failure.message)));
      if (failure.status == 409) await load();
    } finally {
      if (mounted) setState(() => saving = false);
    }
  }

  bool get canLock =>
      canAcknowledge &&
      !loading &&
      !saving &&
      detail!.flag('isAcknowledged') &&
      !detail!.flag('isPreparationLocked') &&
      detail!.text('snapshotToken').isNotEmpty;

  bool confirming = false;

  Future<void> lockPreparation([SchoolRecord? room]) async {
    if (confirming ||
        !canLock ||
        (room != null && room.text('classId').isEmpty)) {
      return;
    }
    confirming = true;
    final token = detail!.text('snapshotToken');
    final scope =
        "${room?.text('className') ?? 'Tất cả lớp'} · ${mealName(widget.day.text('sessionType'))} · ${shortDate(widget.day.text('date'))}";
    final agreed = await showDialog<bool>(
      context: context,
      builder: (dialog) => AlertDialog(
        scrollable: true,
        title: const Text('Bắt đầu chế biến?'),
        content: Text(
          '$scope\nSau khi khóa, giáo viên không thể đề xuất và quản lý không thể duyệt tăng giảm suất trong phạm vi này.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(dialog, false),
            child: const Text('Quay lại'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(dialog, true),
            child: const Text('Khóa chế biến'),
          ),
        ],
      ),
    );
    confirming = false;
    if (!mounted || agreed != true || !canLock) return;
    setState(() => saving = true);
    try {
      final result = await submitKitchenAction(
        context,
        review: PreparationReview(
          controller,
          widget.day.text('mealDayId'),
          room?.text('classId'),
          token,
          initial: detail,
        ),
        scope: scope,
        action: 'khóa chế biến',
        submit: (reviewedIds) {
          if (widget.today() != widget.day.text('date')) {
            throw const SchoolFailure('Đã qua ngày ăn.');
          }
          return controller.execute(
            SchoolOperation.lockPreparation,
            context: selected,
            input: {
              'snapshotToken': token,
              if (room != null) 'classId': room.text('classId'),
              'confirmClosePendingAmendments': reviewedIds != null,
              'expectedPendingAmendmentIds': ?reviewedIds,
            },
          );
        },
      );
      if (!mounted || result == null) return;
      workflowNotice(
        context,
        "Đã khóa chế biến. Số yêu cầu hết hạn: ${result.summary.number('expiredAmendmentCount')}.",
      );
      await load();
    } on SchoolFailure catch (failure) {
      if (!mounted) return;
      workflowNotice(context, failure.message);
      if (failure.status == 409) await load();
    } finally {
      if (mounted) setState(() => saving = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !saving,
    child: Scaffold(
      bottomNavigationBar:
          canAcknowledge &&
              detail != null &&
              !detail!.flag('isAcknowledged') &&
              !loading
          ? AnimatedPadding(
              duration: const Duration(milliseconds: 150),
              padding: EdgeInsets.only(
                bottom: MediaQuery.viewInsetsOf(context).bottom,
              ),
              child: SafeArea(
                top: false,
                minimum: const EdgeInsets.all(16),
                child: FilledButton(
                  onPressed: reviewed && !saving ? acknowledge : null,
                  child: Text(saving ? 'Đang xác nhận…' : 'Xác nhận tiếp nhận'),
                ),
              ),
            )
          : null,
      appBar: AppBar(
        title: Text(
          "${mealName(widget.day.text('sessionType'))} · ${shortDate(widget.day.text('date'))}",
        ),
        actions: [
          IconButton(
            tooltip: 'Tải lại bản suất',
            onPressed: loading || saving ? null : load,
            icon: const Icon(Icons.refresh),
          ),
        ],
      ),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            if (loading) const LinearProgressIndicator(),
            if (error != null)
              Column(
                children: [
                  Text(error!),
                  TextButton(onPressed: load, child: const Text('Thử lại')),
                ],
              ),
            if (detail != null) ...[
              MealMetric(
                label: 'Số suất cần chuẩn bị',
                value: '${detail!.number('appliedTotal')} suất',
                detail:
                    'Gốc ${detail!.number('originalTotal')} · Chênh lệch ${detail!.number('totalDiff')}',
              ),
              PublishedMenuInfo(detail!),
              if (detail!.number('pendingAmendmentCount') > 0)
                Text(
                  "${detail!.number('pendingAmendmentCount')} yêu cầu điều chỉnh đang chờ duyệt.",
                ),
              if (detail!.flag('isPreparationLocked'))
                const Text('Đã khóa chế biến tất cả lớp.')
              else if (canLock)
                FilledButton(
                  onPressed: () => lockPreparation(),
                  child: const Text('Bắt đầu chế biến tất cả lớp'),
                ),
              for (final room in detail!.records('classDiffs'))
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        Text(
                          '${room.text('className')} · Bản ${room.number('currentVersion')}',
                          style: Theme.of(context).textTheme.titleMedium,
                        ),
                        Text(
                          '${room.number('originalCount')} → ${room.number('appliedCount')} suất · Điều chỉnh tổng: ${room.number('kitchenAdjustment')}',
                        ),
                        if (room.flag('hasServing'))
                          const Text('Đã ghi nhận phục vụ')
                        else if (room.flag('isPreparationLocked'))
                          const Text('Đã khóa chế biến')
                        else if (canLock)
                          OutlinedButton(
                            onPressed: () => lockPreparation(room),
                            child: const Text('Bắt đầu chế biến lớp này'),
                          ),
                        if (!room.flag('hasCompleteRoster'))
                          const Text('Chưa đủ dữ liệu lịch sử để đối chiếu trẻ')
                        else
                          ExpansionTile(
                            title: Text(
                              '+${room.records('addedStudents').length} / −${room.records('removedStudents').length} trẻ',
                            ),
                            children: [
                              Text(
                                'Thêm: ${names(room.records('addedStudents'))}',
                              ),
                              Text(
                                'Bớt: ${names(room.records('removedStudents'))}',
                              ),
                            ],
                          ),
                      ],
                    ),
                  ),
                ),
              if (detail!.flag('isAcknowledged'))
                const Text('Bếp đã tiếp nhận bản suất hiện hành.')
              else if (canAcknowledge) ...[
                if (history.isNotEmpty)
                  const Text(
                    'Bản suất đã thay đổi. Hãy đối chiếu và tiếp nhận lại.',
                  ),
                CheckboxListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text(
                    'Tôi đã đối chiếu số suất và thay đổi của bản đang hiển thị',
                  ),
                  value: reviewed,
                  onChanged: saving
                      ? null
                      : (value) => setState(() => reviewed = value == true),
                ),
                TextField(
                  controller: note,
                  enabled: !saving,
                  maxLength: 500,
                  maxLines: 3,
                  decoration: const InputDecoration(
                    labelText: 'Ghi chú tiếp nhận',
                  ),
                ),
              ] else if (controller.allows(SchoolOperation.acknowledgeKitchen))
                const Text(
                  'Chỉ xem. Bếp chỉ được tiếp nhận vào đúng ngày ăn (giờ Việt Nam).',
                )
              else
                const Text('Bếp chưa tiếp nhận bản suất hiện hành.'),
              ExpansionTile(
                title: Text('Lịch sử tiếp nhận · ${history.length}'),
                children: [
                  if (history.isEmpty) const Text('Chưa có lịch sử tiếp nhận.'),
                  for (final entry in history)
                    ListTile(
                      title: Text(
                        '${entry.number('portionsCount')} suất · ${entry.text('acknowledgedByName')}',
                      ),
                      subtitle: Text(
                        '${displayValue(entry['acknowledgedAt'])}\n${entry.text('snapshotToken') == detail!.text('snapshotToken') ? 'Bản hiện hành' : 'Bản trước hoặc chưa có thông tin phiên bản'}\n${entry.text('note')}',
                      ),
                    ),
                ],
              ),
            ],
          ],
        ),
      ),
    ),
  );
  String names(List<SchoolRecord> children) => children.isEmpty
      ? 'Không có'
      : children.map((child) => child.text('studentName')).join(', ');
}
