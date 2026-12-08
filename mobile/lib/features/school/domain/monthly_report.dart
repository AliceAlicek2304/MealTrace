import 'school_models.dart';

bool validMonthlyReportId(String value) => RegExp(
  r'^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$',
  caseSensitive: false,
).hasMatch(value);

class MonthlyReportReference {
  const MonthlyReportReference(this.id, {this.artifactId = ''});

  final String id;
  final String artifactId;

  static MonthlyReportReference? parse(String input) {
    final value = input.trim();
    if (validMonthlyReportId(value)) return MonthlyReportReference(value);
    final url = Uri.tryParse(value);
    if (url == null || !{'http', 'https'}.contains(url.scheme)) return null;
    final fragment = Uri.tryParse(url.fragment);
    if (fragment == null || fragment.path != '/reports') return null;
    final report = fragment.queryParameters['reportId'] ?? '';
    final artifact = fragment.queryParameters['artifactId'] ?? '';
    if (!validMonthlyReportId(report) ||
        (artifact.isNotEmpty && !validMonthlyReportId(artifact))) {
      return null;
    }
    return MonthlyReportReference(report, artifactId: artifact);
  }

  Map<String, Object?> get query => {
    'id': id,
    if (artifactId.isNotEmpty) ...{
      'view': 'recomputed',
      'artifactId': artifactId,
    },
  };
}

class MonthlyReportScope {
  MonthlyReportScope(
    this.start,
    this.end,
    Iterable<String> classes,
    Iterable<String> meals,
  ) : classes = List.unmodifiable(classes.toSet().toList()..sort()),
      meals = List.unmodifiable(meals.toSet().toList()..sort());

  final String start;
  final String end;
  final List<String> classes;
  final List<String> meals;

  bool get valid {
    final from = DateTime.tryParse(start);
    final through = DateTime.tryParse(end);
    if (from == null || through == null) return false;
    final days = through.difference(from).inDays;
    return days >= 0 &&
        days <= 30 &&
        classes.isNotEmpty &&
        classes.length <= 50 &&
        meals.isNotEmpty &&
        meals.length <= 10 &&
        meals.every((type) => type.trim().isNotEmpty && type.length <= 60);
  }

  Map<String, Object?> get input => {
    'periodStart': start,
    'periodEnd': end,
    'classIds': classes,
    'mealTypes': meals,
  };
}

Map<String, Object?> monthlyDraftGuard(SchoolRecord draft) => {
  'expectedVersion': draft.number('version'),
  'inputsHash': draft.text('inputsHash'),
};

num? reportNutrientTotal(SchoolRecord? total) {
  if (total == null || total['unknownUses'] != 0) return null;
  final value = total['roundedTotalIfKnown'];
  return value is num ? value : null;
}

String? latestMonthlyMealDate(Iterable<SchoolRecord> meals) {
  final dates =
      meals
          .map((meal) => meal.text('date'))
          .where(
            (value) =>
                RegExp(r'^\d{4}-\d{2}-\d{2}$').hasMatch(value) &&
                DateTime.tryParse(value) != null,
          )
          .toList()
        ..sort();
  return dates.isEmpty ? null : dates.last;
}

String? monthlyRecomputeValidationMessage({
  required DateTime? validAt,
  required DateTime? knownAt,
  required String reason,
  required String? latestMealDate,
  DateTime? now,
}) {
  if (validAt == null ||
      knownAt == null ||
      validAt.isAfter(knownAt) ||
      knownAt.isAfter((now ?? DateTime.now()).toUtc()) ||
      reason.trim().isEmpty) {
    return 'Chọn thời điểm hiệu lực trước hoặc bằng thời điểm ghi nhận, rồi nhập lý do.';
  }
  if (latestMealDate != null) {
    final schoolTime = validAt.toUtc().add(const Duration(hours: 7));
    final date =
        '${schoolTime.year.toString().padLeft(4, '0')}-'
        '${schoolTime.month.toString().padLeft(2, '0')}-'
        '${schoolTime.day.toString().padLeft(2, '0')}';
    if (date.compareTo(latestMealDate) < 0) {
      return 'Thời điểm hiệu lực phải từ ngày bữa ăn cuối trong báo cáo '
          '(${schoolDateDisplay(latestMealDate)}) trở đi. Mốc này chưa bảo đảm dữ liệu lịch sử đã đầy đủ.';
    }
  }
  return null;
}
