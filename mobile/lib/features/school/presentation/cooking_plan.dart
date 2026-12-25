import '../domain/school_models.dart';
import '../domain/serving_draft.dart';
import 'school_controller.dart';

typedef CookingPlan = ({
  int settledCount,
  ServingFields creation,
  List<ServingDishDraft> dishes,
});

Future<CookingPlan> loadCookingPlan(
  SchoolController school,
  SchoolRecord day,
  SchoolRecord classroom,
) async {
  final dayId = day.text('mealDayId');
  final classId = classroom.text('classId');
  final mealDate = day.text('date');
  final results = await Future.wait([
    school.execute(SchoolOperation.portions, context: {'dayId': dayId}),
    school.execute(
      SchoolOperation.menus,
      input: {'from': mealDate, 'to': mealDate},
    ),
  ]);
  final portion = results[0].records
      .where((item) => item.text('classId') == classId)
      .firstOrNull;
  final menu = results[1].records
      .where(
        (item) =>
            item.text('mealDayId') == dayId &&
            item.text('publishedVersionId').isNotEmpty,
      )
      .firstOrNull;
  final settlementId = portion?.text('settlementId') ?? '';
  if (settlementId.isEmpty ||
      day.text('snapshotToken').isEmpty ||
      portion?.number('version') !=
          classroom.number('version', classroom.number('currentVersion'))) {
    throw const SchoolFailure(
      'Bản chốt suất đã thay đổi. Tải lại phiên ăn rồi thử lại.',
    );
  }
  if (menu == null) {
    throw const SchoolFailure('Phiên ăn chưa có thực đơn công bố.');
  }
  final detail = await school.execute(
    SchoolOperation.menuDetail,
    context: {'id': menu.text('id')},
    input: {'version': menu.number('publishedVersion')},
  );
  final currentMenu = detail.summary.record('latest');
  if (currentMenu == null ||
      currentMenu.text('versionId') != menu.text('publishedVersionId')) {
    throw const SchoolFailure(
      'Không tải được đúng phiên bản thực đơn đã công bố.',
    );
  }
  final dishes = currentMenu.records('dishes');
  if (dishes.isEmpty) {
    throw const SchoolFailure('Thực đơn chưa có món để ghi nhận.');
  }
  return (
    settledCount: classroom.number('appliedCount'),
    creation: {
      'mealDayId': dayId,
      'classId': classId,
      'menuVersionId': currentMenu.text('versionId'),
      'settlementId': settlementId,
      'snapshotToken': day.text('snapshotToken'),
    },
    dishes: [
      for (final dish in dishes)
        ServingDishDraft(dish.text('recipeName'), {
          'plannedRecipeVersionId': dish.text('recipeVersionId'),
          'actualRecipeVersionId': dish.text('recipeVersionId'),
        }),
    ],
  );
}
