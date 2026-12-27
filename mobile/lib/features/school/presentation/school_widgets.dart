import 'package:flutter/material.dart';
import '../../../core/presentation/mealtrace_brand.dart';
import '../domain/school_models.dart';
import 'school_controller.dart';
import 'school_forms.dart';
import '../../../core/presentation/meal_widgets.dart';

const fieldLabels = <String, String>{
  'signedAt': 'Ngày ký',
  'createdAt': 'Ngày tạo',
  'energyKcalPerPortion': 'Năng lượng mỗi suất (kcal)',
  'costPerPortion': 'Chi phí mỗi suất',
  'lastPasswordResetAt': 'Đặt lại mật khẩu gần nhất',
  'dateOfBirth': 'Ngày sinh',
  'gender': 'Giới tính',
  'fileName': 'File',
  'sheetName': 'Sheet',
  'importedAt': 'Thời gian nhập',
  'importedByName': 'Người nhập',
  'row': 'Dòng trong file',
  'requestCount': 'Số yêu cầu',
  'selectedRequests': 'Yêu cầu đã chọn',
  'revocationReason': 'Lý do thu hồi',
  'revokedAt': 'Ngày thu hồi',
  'parentName': 'Phụ huynh',
  'parentPhone': 'SĐT phụ huynh',
  'relationship': 'Quan hệ',
  'note': 'Ghi chú',
  'fullName': 'Họ tên',
  'studentName': 'Trẻ',
  'className': 'Lớp',
  'name': 'Tên',
  'code': 'Năm học',
  'studentCode': 'Mã trẻ',
  'email': 'Email',
  'phoneNumber': 'SĐT',
  'roles': 'Vai trò',
  'status': 'Trạng thái',
  'schoolYear': 'Năm học',
  'date': 'Ngày ăn',
  'mealType': 'Bữa ăn',
  'cutoffAt': 'Giờ chốt',
  'isSettled': 'Đã chốt',
  'isCancelled': 'Đã hủy',
  'cancellationReason': 'Lý do hủy',
  'isActive': 'Đang học',
  'studentCount': 'Trẻ đang học',
  'parents': 'Phụ huynh',
  'fromDate': 'Từ ngày',
  'toDate': 'Đến ngày',
  'startDate': 'Ngày bắt đầu',
  'endDate': 'Ngày kết thúc',
  'reason': 'Lý do',
  'endReason': 'Lý do kết thúc',
  'reportedAt': 'Ngày báo',
  'cancelledAt': 'Ngày hủy',
  'revision': 'Phiên bản',
  'expectedRevision': 'Phiên bản đối chiếu',
  'version': 'Bản suất',
  'count': 'Số suất',
  'originalCount': 'Suất gốc',
  'kitchenAdjustment': 'Điều chỉnh tổng số suất',
  'students': 'Trẻ có suất',
  'studentNames': 'Trẻ có suất',
  'decisions': 'Nguồn suất đã lưu',
  'willEat': 'Có suất',
  'wasEating': 'Suất trước điều chỉnh',
  'source': 'Nguồn',
  'original': 'Bản gốc',
  'current': 'Bản hiện hành',
  'before': 'Bản trước',
  'after': 'Bản sau',
  'added': 'Trẻ được thêm suất',
  'removed': 'Trẻ không còn suất',
  'quantity': 'Số suất',
  'isQuantityOnly': 'Điều chỉnh tổng số suất không gắn với trẻ',
  'baseVersion': 'Bản suất làm căn cứ',
  'requestedAt': 'Ngày yêu cầu',
  'requestedByName': 'Người yêu cầu',
  'reviewedAt': 'Ngày duyệt',
  'reviewedByName': 'Người duyệt',
  'reviewReason': 'Lý do quyết định',
  'action': 'Thao tác',
  'latestAction': 'Ngoại lệ hiện tại',
  'latestReason': 'Lý do ngoại lệ',
  'parentReportedAbsent': 'Phụ huynh báo không ăn',
  'recordedAt': 'Ngày ghi nhận',
  'actorName': 'Người ghi nhận',
  'isLegacy': 'Dữ liệu cũ',
  'sequence': 'Thứ tự',
  'inspectorAccessUntil': 'Quyền thanh tra đến',
  'isOpen': 'Có tổ chức ăn',
  'isException': 'Ngày đặc biệt',
  'locked': 'Đã khóa',
  'mealTypes': 'Bữa ăn',
  'weekdays': 'Ngày trong tuần',
  'from': 'Từ ngày',
  'to': 'Đến ngày',
  'sessions': 'Các phiên ăn',
  'kind': 'Loại',
  'publishedAt': 'Ngày công bố',
  'settledPortions': 'Suất đã chốt',
  'dishes': 'Món ăn',
  'settlements': 'Lịch sử bản chốt',
  'evidence': 'Kiểm thực',
  'description': 'Mô tả',
  'capturedAt': 'Ngày ghi nhận',
  'syncedAt': 'Ngày đồng bộ',
  'photoUrl': 'Ảnh minh chứng',
  'message': 'Thông báo',
  'enabled': 'Đã bật gửi tin',
  'notification': 'Kết quả gửi tin',
  'created': 'Đã tạo',
  'restored': 'Khôi phục',
  'existing': 'Đã có',
  'createCount': 'Số phiên sẽ tạo',
  'restoreCount': 'Số phiên khôi phục',
  'existingCount': 'Phiên đã có',
  'sourceYearCode': 'Sao chép từ năm',
  'isConfigured': 'Đã cấu hình',
  'total': 'Tổng số',
  'hasCompleteRoster': 'Có đầy đủ danh sách trẻ',
  'hasOriginalSources': 'Có nguồn bản gốc',
  'canRequest': 'Có thể yêu cầu điều chỉnh',
  'canEdit': 'Có thể sửa trước chốt',
};
const valueLabels = {
  ...roleLabels,
  'MALE': 'Nam',
  'FEMALE': 'Nữ',
  'OTHER': 'Khác',
  'ACTIVE': 'Hoạt động',
  'SUSPENDED': 'Tạm khóa',
  'PENDING': 'Chờ duyệt',
  'EXPIRED': 'Hết hạn',
  'APPROVED': 'Đã duyệt',
  'REJECTED': 'Đã từ chối',
  'DEFAULT': 'Mặc định',
  'Breakfast': 'Bữa sáng',
  'Lunch': 'Bữa trưa',
  'Snack': 'Bữa phụ',
  'AfternoonSnack': 'Bữa phụ',
  'Afternoon Snack': 'Bữa phụ',
  'afternoon_snack': 'Bữa phụ',
  'PARENT_ABSENCE': 'Phụ huynh báo không ăn',
  'STAFF_EAT': 'Ngoại lệ có suất',
  'STAFF_ABSENT': 'Ngoại lệ không có suất',
  'APPROVED_AMENDMENT': 'Điều chỉnh đã duyệt',
  'LEGACY_OR_CURRENT_ENROLLMENT': 'Ghi danh / nguồn cũ',
  'EAT': 'Có suất',
  'ABSENT': 'Không có suất',
  'OPEN': 'Có tổ chức ăn',
  'CLOSED': 'Ngày nghỉ',
  'CREATE': 'Tạo mới',
  'RESTORE': 'Khôi phục',
  'REVOKED': 'Đã thu hồi',
  'FATHER': 'Cha',
  'MOTHER': 'Mẹ',
  'GUARDIAN': 'Người giám hộ',
  'EXISTS': 'Đã có, bỏ qua',
  'LOCKED': 'Đã khóa, bỏ qua',
  'OTHER_YEAR': 'Thuộc năm khác',
  'SCHEDULE': 'Lịch tuần',
  'GENERATE': 'Tạo phiên',
  'ACCEPTED': 'Đã tiếp nhận gửi tin',
  'FAILED': 'Gửi thất bại',
  'DISABLED': 'Chưa bật',
  'UNKNOWN': 'Chưa xác định kết quả gửi',
};

String displayValue(Object? value) {
  if (value == null || value == '') return '—';
  if (value is bool) return value ? 'Có' : 'Không';
  if (value is List<Object?>) {
    return value.isEmpty ? 'Chưa có' : value.map(displayValue).join(' · ');
  }
  final text = value.toString();
  final parsed = text.contains('T') ? DateTime.tryParse(text) : null;
  if (parsed != null) {
    final time = parsed.toUtc().add(const Duration(hours: 7));
    return '${time.day.toString().padLeft(2, '0')}/${time.month.toString().padLeft(2, '0')}/${time.year} ${time.hour.toString().padLeft(2, '0')}:${time.minute.toString().padLeft(2, '0')}';
  }
  if (RegExp(r'^\d{4}-\d{2}-\d{2}$').hasMatch(text)) {
    return schoolDateDisplay(text);
  }
  return valueLabels[text] ?? text;
}

String? schoolDateInputToIso(String value) {
  final match = RegExp(r'^(\d{2})/(\d{2})/(\d{4})$').firstMatch(value.trim());
  if (match == null) return null;
  final day = int.parse(match.group(1)!);
  final month = int.parse(match.group(2)!);
  final year = int.parse(match.group(3)!);
  if (month < 1 || month > 12 || day < 1) return null;
  final daysInMonth = DateTime.utc(year, month + 1, 0).day;
  if (day > daysInMonth) return null;
  return '${match.group(3)}-${match.group(2)}-${match.group(1)}';
}

String schoolRecordTitle(SchoolRecord record) => record.text('mealType').isEmpty
    ? record.title
    : displayValue(record.text('mealType'));

class PublishedMenuInfo extends StatelessWidget {
  const PublishedMenuInfo(this.session, {super.key});
  final SchoolRecord session;

  @override
  Widget build(BuildContext context) {
    final menu = session.record('publishedMenu');
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 10),
      child: Text(
        menu == null
            ? 'Chưa có thực đơn công bố.'
            : "Thực đơn đã công bố · Bản ${menu.number('version')}\n${menu.values('dishes').join(' · ')}",
      ),
    );
  }
}

class RecordDetails extends StatelessWidget {
  const RecordDetails({super.key, required this.record, this.compact = false});
  final SchoolRecord record;
  final bool compact;
  @override
  Widget build(BuildContext context) {
    final entries = record.fields.entries
        .where(
          (entry) => fieldLabels.containsKey(entry.key) && entry.value != null,
        )
        .toList();
    final primary =
        [
              'date',
              'mealType',
              'count',
              'studentCount',
              'className',
              'phoneNumber',
              'parentPhone',
              'status',
              'fromDate',
              'toDate',
              'isActive',
              'isSettled',
              'willEat',
              'startDate',
              'endDate',
            ]
            .expand((key) => entries.where((entry) => entry.key == key))
            .take(3)
            .toList();
    if (record.flag('isCancelled')) {
      final cancelled = entries.where((entry) => entry.key == 'isCancelled');
      if (cancelled.isNotEmpty) {
        if (primary.length == 3) primary.removeLast();
        primary.add(cancelled.first);
      }
    }
    final secondary = entries
        .where((entry) => !primary.contains(entry) && entry.key != 'parents')
        .toList();
    Widget row(MapEntry<String, Object?> entry) {
      final value = entry.value;
      if (entry.key == 'photoUrl') {
        final uri = Uri.tryParse(value.toString());
        if (uri == null ||
            !['https', 'http'].contains(uri.scheme) ||
            uri.host.isEmpty ||
            uri.userInfo.isNotEmpty) {
          return const Text('Đường dẫn ảnh không hợp lệ.');
        }
        return TextButton.icon(
          icon: const Icon(Icons.image_outlined),
          label: const Text('Xem ảnh minh chứng'),
          onPressed: () => showDialog<void>(
            context: context,
            builder: (context) => Dialog.fullscreen(
              child: Scaffold(
                appBar: AppBar(
                  title: const MealTraceBrand(iconSize: 26, fontSize: 16),
                ),
                body: Column(
                  children: [
                    Padding(
                      padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
                      child: Align(
                        alignment: Alignment.centerLeft,
                        child: Text(
                          'Ảnh minh chứng',
                          style: Theme.of(context).textTheme.titleLarge,
                        ),
                      ),
                    ),
                    Expanded(
                      child: Center(
                        child: InteractiveViewer(
                          child: Image.network(
                            uri.toString(),
                            fit: BoxFit.contain,
                            errorBuilder: (_, error, stackTrace) => const Padding(
                              padding: EdgeInsets.all(24),
                              child: Text(
                                'Không tải được ảnh. Kiểm tra kết nối rồi mở lại.',
                              ),
                            ),
                            loadingBuilder: (_, child, progress) =>
                                progress == null
                                ? child
                                : const Center(
                                    child: CircularProgressIndicator(),
                                  ),
                          ),
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ),
        );
      }
      if (entry.key == 'notification' && value is SchoolRecord) {
        final message = switch (value.text('status')) {
          'ACCEPTED' =>
            'Yêu cầu gửi tin đã được tiếp nhận. Hãy kiểm tra WhatsApp của phụ huynh.',
          'UNKNOWN' =>
            'Hồ sơ đã lưu; chưa xác định được kết quả gửi tin. Nhờ quản trị viên kiểm tra trước khi gửi lại.',
          'RATE_LIMITED' =>
            'Hồ sơ đã lưu; đợi ít nhất 60 giây trước lần gửi tiếp theo.',
          _ =>
            'Hồ sơ đã lưu nhưng chưa gửi được tin. Liên hệ quản trị viên để được hỗ trợ.',
        };
        return Padding(
          padding: const EdgeInsets.symmetric(vertical: 8),
          child: Text(message),
        );
      }
      if (value is SchoolRecord) {
        return ExpansionTile(
          title: Text(fieldLabels[entry.key]!),
          children: [RecordDetails(record: value)],
        );
      }
      if (value is List<Object?> && value.any((x) => x is SchoolRecord)) {
        final records = value.whereType<SchoolRecord>().toList();
        return ExpansionTile(
          title: Text('${fieldLabels[entry.key]} (${records.length})'),
          children: [
            for (final record in records)
              Padding(
                padding: const EdgeInsets.all(12),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Text(
                      schoolRecordTitle(record),
                      style: const TextStyle(fontWeight: FontWeight.bold),
                    ),
                    RecordDetails(record: record),
                  ],
                ),
              ),
          ],
        );
      }
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: 6),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Expanded(
              flex: 2,
              child: Text(
                fieldLabels[entry.key]!,
                style: TextStyle(
                  color: Theme.of(context).colorScheme.onSurfaceVariant,
                ),
              ),
            ),
            const SizedBox(width: 12),
            Expanded(flex: 3, child: Text(displayValue(value))),
          ],
        ),
      );
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (!compact)
          for (final entry in entries) row(entry)
        else
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final entry in primary)
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 7,
                  ),
                  decoration: BoxDecoration(
                    color:
                        ['ACTIVE', 'APPROVED'].contains(entry.value) ||
                            entry.value == true
                        ? MealColors.mint
                        : MealColors.background,
                    borderRadius: BorderRadius.circular(10),
                  ),
                  child: Text(
                    '${fieldLabels[entry.key]}: ${displayValue(entry.value)}',
                    style: Theme.of(context).textTheme.bodySmall?.copyWith(
                      fontWeight: FontWeight.w600,
                      color:
                          ['ACTIVE', 'APPROVED'].contains(entry.value) ||
                              entry.value == true
                          ? MealColors.green
                          : MealColors.muted,
                    ),
                  ),
                ),
            ],
          ),
        if (compact && record.records('parents').isNotEmpty)
          TextButton(
            onPressed: () => showDialog<void>(
              context: context,
              builder: (context) => AlertDialog(
                title: const Text('Phụ huynh'),
                content: SingleChildScrollView(
                  child: RecordDetails(
                    record: SchoolRecord({
                      'parents': record.records('parents'),
                    }),
                  ),
                ),
                actions: [
                  TextButton(
                    onPressed: () => Navigator.pop(context),
                    child: const Text('Đóng'),
                  ),
                ],
              ),
            ),
            child: Align(
              alignment: Alignment.centerLeft,
              child: Text(
                '${record.records('parents').first.title}${record.records('parents').length > 1 ? ' …' : ''}',
              ),
            ),
          ),
        if (compact && secondary.isNotEmpty)
          ExpansionTile(
            title: const Text('Thông tin thêm'),
            children: [for (final entry in secondary) row(entry)],
          ),
      ],
    );
  }
}

class ReferencePicker extends StatefulWidget {
  const ReferencePicker({
    super.key,
    required this.field,
    required this.controller,
    required this.contextValues,
    required this.selected,
    this.onSelected,
    this.onSelectRecord,
  });
  final SchoolField field;
  final SchoolController controller;
  final Map<String, Object?> contextValues;
  final List<String> selected;
  final void Function(List<String> ids, List<String> labels)? onSelected;
  final ValueChanged<SchoolRecord>? onSelectRecord;
  @override
  State<ReferencePicker> createState() => _ReferencePickerState();
}

class _ReferencePickerState extends State<ReferencePicker> {
  late final Set<String> selected = widget.selected.toSet();
  final search = TextEditingController();
  final selectedLabels = <String, String>{};
  List<SchoolRecord> records = [];
  int page = 1, total = 0, pageSize = 25, generation = 0;
  bool busy = true;
  String? error;
  @override
  void initState() {
    super.initState();
    load();
  }

  String id(SchoolRecord record) => record.text('id').isNotEmpty
      ? record.text('id')
      : record.text('studentId').isNotEmpty
      ? record.text('studentId')
      : record.text('code');
  Future<void> load() async {
    final current = ++generation;
    setState(() {
      busy = true;
      error = null;
    });
    final op = widget.field.reference!;
    final input = <String, Object?>{
      'page': page,
      'pageSize': 25,
      'search': search.text.trim(),
    };
    if (op == SchoolOperation.scopes) {
      input.addAll({
        'classPage': page,
        'studentPage': page,
        'selectedClassIds': widget.field.collection == 'classes'
            ? selected.join(',')
            : '',
        'selectedStudentIds': widget.field.collection == 'students'
            ? selected.join(',')
            : '',
      });
    }
    if (op == SchoolOperation.amendments) {
      input.addAll({'candidatePage': page, 'q': search.text.trim()});
    }
    try {
      final result = await widget.controller.execute(
        op,
        context: op == SchoolOperation.amendments
            ? {
                'dayId': widget.contextValues['dayId'],
                'classId': widget.contextValues['classId'],
              }
            : const {},
        input: input,
      );
      if (!mounted || current != generation) return;
      var rows = widget.field.collection == null
          ? result.records
          : result.summary.records(widget.field.collection!);
      if (op == SchoolOperation.parentLinkClasses &&
          widget.contextValues['schoolYear'] != null) {
        rows = rows
            .where(
              (x) => x.text('schoolYear') == widget.contextValues['schoolYear'],
            )
            .toList();
      }
      final totalKey = op == SchoolOperation.amendments
          ? 'candidateTotal'
          : widget.field.collection == 'classes'
          ? 'classTotal'
          : 'studentTotal';
      final serverPaged =
          op != SchoolOperation.assignedClasses &&
          op != SchoolOperation.years &&
          op != SchoolOperation.children &&
          op != SchoolOperation.parentLinkClasses &&
          op != SchoolOperation.reviewLinkClasses;
      total = serverPaged
          ? result.summary.number(totalKey, result.total)
          : rows.length;
      pageSize = result.pageSize;
      if (!serverPaged && search.text.trim().isNotEmpty) {
        rows = rows
            .where(
              (row) => row.title.toLowerCase().contains(
                search.text.trim().toLowerCase(),
              ),
            )
            .toList();
      }
      if (!serverPaged) {
        total = rows.length;
        rows = rows.skip((page - 1) * pageSize).take(pageSize).toList();
      }
      setState(() {
        records = rows;
        for (final row in rows) {
          selectedLabels[id(row)] = row.title;
        }
        busy = false;
      });
    } on SchoolFailure catch (failure) {
      if (mounted && current == generation) {
        setState(() {
          error = failure.message;
          busy = false;
        });
      }
    }
  }

  @override
  void dispose() {
    generation++;
    search.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final multi = widget.field.kind == FieldKind.references;
    return Scaffold(
      appBar: AppBar(
        title: widget.controller.roles.contains('TEACHER')
            ? const MealTraceBrand(iconSize: 26, fontSize: 16)
            : Text(widget.field.label),
      ),
      body: SafeArea(
        child: Column(
          children: [
            if (widget.controller.roles.contains('TEACHER'))
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 16, 16, 0),
                child: Align(
                  alignment: Alignment.centerLeft,
                  child: Text(
                    widget.field.label,
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                ),
              ),
            Padding(
              padding: const EdgeInsets.all(16),
              child: TextField(
                controller: search,
                decoration: InputDecoration(
                  labelText: 'Tìm kiếm',
                  suffixIcon: IconButton(
                    icon: const Icon(Icons.search),
                    onPressed: () {
                      page = 1;
                      load();
                    },
                  ),
                ),
                onSubmitted: (_) {
                  page = 1;
                  load();
                },
              ),
            ),
            if (error != null)
              Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  children: [
                    Text(error!),
                    TextButton(onPressed: load, child: const Text('Thử lại')),
                  ],
                ),
              ),
            if (busy) const LinearProgressIndicator(),
            Expanded(
              child: ListView(
                children: [
                  if (!busy && error == null && records.isEmpty)
                    const Padding(
                      padding: EdgeInsets.all(24),
                      child: Text('Không có dữ liệu phù hợp.'),
                    ),
                  for (final record in records)
                    CheckboxListTile(
                      title: Text(schoolRecordTitle(record)),
                      subtitle: record.text('schoolYear').isNotEmpty
                          ? Text(record.text('schoolYear'))
                          : record.text('className').isNotEmpty
                          ? Text(record.text('className'))
                          : null,
                      value: selected.contains(id(record)),
                      onChanged: busy
                          ? null
                          : (checked) {
                              if (!multi) {
                                widget.onSelected?.call(
                                  [id(record)],
                                  [schoolRecordTitle(record)],
                                );
                                widget.onSelectRecord?.call(record);
                                Navigator.pop(context, <String>[id(record)]);
                                return;
                              }
                              setState(() {
                                if (checked == true) {
                                  selected.add(id(record));
                                } else {
                                  selected.remove(id(record));
                                }
                              });
                            },
                    ),
                ],
              ),
            ),
            Row(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                IconButton(
                  tooltip: 'Trang trước',
                  onPressed: !busy && page > 1
                      ? () {
                          page--;
                          load();
                        }
                      : null,
                  icon: const Icon(Icons.chevron_left),
                ),
                Text('Trang $page · $total mục'),
                IconButton(
                  tooltip: 'Trang sau',
                  onPressed: !busy && page * pageSize < total
                      ? () {
                          page++;
                          load();
                        }
                      : null,
                  icon: const Icon(Icons.chevron_right),
                ),
              ],
            ),
            Padding(
              padding: const EdgeInsets.all(16),
              child: MealActions(
                actions: [
                  if (!widget.field.required)
                    MealAction('Bỏ chọn', () {
                      widget.onSelected?.call([], []);
                      Navigator.pop(context, <String>[]);
                    }),
                  if (multi)
                    MealAction('Chọn ${selected.length} mục', () {
                      widget.onSelected?.call(
                        selected.toList(),
                        selected
                            .map((id) => selectedLabels[id] ?? 'Mục đã chọn')
                            .toList(),
                      );
                      Navigator.pop(context, selected.toList());
                    }, primary: true),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
