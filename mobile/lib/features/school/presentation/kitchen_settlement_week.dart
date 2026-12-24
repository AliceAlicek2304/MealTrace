import '../domain/school_models.dart';
import 'kitchen_workflow_widgets.dart' show mealName;
import 'school_controller.dart';

enum ReceptionStatus {
  pending('Chưa chốt'),
  waiting('Chưa tiếp nhận'),
  received('Đã tiếp nhận'),
  unavailable('Chưa tải được bản chốt');

  const ReceptionStatus(this.label);
  final String label;
}

class KitchenMeal {
  KitchenMeal(this.plan, this.settlement);
  final SchoolRecord plan;
  final SchoolRecord? settlement;
  String get date => plan.text('date');
  String get name => mealName(plan.text('mealType'));
  ReceptionStatus get status {
    if (settlement == null) {
      return plan['settledPortions'] == null
          ? ReceptionStatus.pending
          : ReceptionStatus.unavailable;
    }
    return settlement!.flag('isAcknowledged')
        ? ReceptionStatus.received
        : ReceptionStatus.waiting;
  }
}

class KitchenSettlementWeek {
  KitchenSettlementWeek(String date) {
    final day = DateTime.parse('${date}T00:00:00Z');
    monday = day.subtract(Duration(days: day.weekday - DateTime.monday));
  }

  late final DateTime monday;
  String dayAt(int offset) =>
      monday.add(Duration(days: offset)).toIso8601String().substring(0, 10);
  late final dates = List.generate(7, dayAt);

  Future<List<KitchenMeal>> load(SchoolController controller) async {
    final calendar = await controller.execute(
      SchoolOperation.kitchenMealDays,
      input: {'from': dates.first, 'to': dates.last},
    );
    final plans = calendar.records.where(
      (row) => !row.flag('isCancelled') && dates.contains(row.text('date')),
    );
    // The calendar includes upcoming meals. Search accepts a single date,
    // so only request dates with settlements, including zero-portion meals.
    final settledDates = {
      for (final row in plans)
        if (row['settledPortions'] != null) row.text('date'),
    };
    final results = await Future.wait(
      settledDates.map((date) async {
        try {
          return await controller.execute(
            SchoolOperation.kitchenSettlements,
            input: {'date': date, 'page': 1, 'pageSize': 100},
          );
        } on SchoolFailure catch (e) {
          if (e.status == 401 || e.status == 403) rethrow;
          // Preserve the other days. A missing snapshot is always read-only.
          return null;
        }
      }),
    );
    final byId = {
      for (final result in results)
        for (final row in result?.records ?? const <SchoolRecord>[])
          if (row.text('mealDayId').isNotEmpty) row.text('mealDayId'): row,
    };
    final meals = plans.map((plan) {
      final snapshot = byId[plan.text('id')];
      return KitchenMeal(
        plan,
        snapshot?.text('date') == plan.text('date') ? snapshot : null,
      );
    }).toList();
    meals.sort(
      (a, b) => a.plan.text('cutoffAt').compareTo(b.plan.text('cutoffAt')),
    );
    return meals;
  }
}
