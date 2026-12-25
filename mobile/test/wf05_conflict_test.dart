import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mealtrace_mobile/features/school/domain/school_models.dart';
import 'package:mealtrace_mobile/features/school/domain/serving_draft.dart';
import 'package:mealtrace_mobile/features/school/presentation/cooking_page.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_controller.dart';
import 'package:mealtrace_mobile/features/school/presentation/serving_editor.dart';

import 'support/school_fixtures.dart' show FakeSchoolRepository;

const plan = {
  'mealDayId': 'day',
  'classId': 'room',
  'menuVersionId': 'menu',
  'settlementId': 'settled',
  'snapshotToken': 'token',
};
const dish = ServingDishDraft('Canh', {
  'plannedRecipeVersionId': 'A',
  'actualRecipeVersionId': 'A',
});
SchoolResult result(
  Map<String, Object?> data, [
  List<SchoolRecord> rows = const [],
]) => SchoolResult(summary: SchoolRecord(data), records: rows);

void main() {
  testWidgets(
    'two kitchens edit one class, stale save preserves draft until explicit successful reload',
    (tester) async {
      var revision = 1;
      var offline = false;
      final writes = <int>[];
      final repository = FakeSchoolRepository();
      repository.handler = (op, context, input) async {
        if (offline) throw const SchoolFailure('Mất kết nối');
        switch (op) {
          case SchoolOperation.cookingPreparation:
            expect(input, {'mealDayId': 'day', 'classId': 'room'});
            return result({
              ...plan,
              'revision': revision,
              'dishes': [
                {
                  ...dish.fields,
                  'ingredients': [
                    {'ingredientId': 'item', 'quantity': 100, 'unit': 'g'},
                  ],
                },
              ],
            });
          case SchoolOperation.savePreparation:
            expect(input['classId'], 'room');
            expect(input['mealDayId'], 'day');
            writes.add(input['expectedRevision'] as int);
            if (input['expectedRevision'] != revision) {
              throw const SchoolFailure(
                'Bản cũ',
                status: 409,
                code: 'STALE_PREPARATION',
              );
            }
            return result({'revision': ++revision});
          case SchoolOperation.kitchenDiff:
            return result({
              ...plan,
              'date': '2026-12-02',
              'isAcknowledged': true,
              'isPreparationLocked': true,
              'classDiffs': [
                {'classId': 'room', 'currentVersion': 2, 'appliedCount': 21},
              ],
            });
          case SchoolOperation.portions:
            return result({}, [
              SchoolRecord({
                'classId': 'room',
                'settlementId': 'settled',
                'version': 2,
                'count': 21,
              }),
            ]);
          case SchoolOperation.menus:
            return result({}, [
              SchoolRecord({
                'id': 'm',
                'publishedVersion': 1,
                'publishedVersionId': 'menu',
                'mealDayId': 'day',
              }),
            ]);
          case SchoolOperation.menuDetail:
            return result({
              'latest': {
                'versionId': 'menu',
                'dishes': [
                  {'recipeVersionId': 'A', 'recipeName': 'Canh'},
                ],
              },
            });
          default:
            throw StateError(op.name);
        }
      };
      final a = SchoolController(repository, ['KITCHEN_STAFF'], () async {});
      final b = SchoolController(repository, ['KITCHEN_STAFF'], () async {});
      addTearDown(a.dispose);
      addTearDown(b.dispose);
      await tester.pumpWidget(
        MaterialApp(
          home: CookingPage(
            controller: a,
            title: 'A1',
            date: '2026-12-02',
            settledCount: 20,
            creation: plan,
            dishes: const [dish],
          ),
        ),
      );
      await tester.pumpAndSettle();
      Future<void> tap(String label) async {
        final finder = find.text(label);
        await tester.ensureVisible(finder);
        await tester.pumpAndSettle();
        await tester.tap(finder);
        await tester.pumpAndSettle();
      }

      await tap('Canh');
      await tester.enterText(find.byType(TextField).first, '18');
      await tap('Lưu món');
      await b.execute(
        SchoolOperation.savePreparation,
        input: {...plan, 'expectedRevision': 1},
      );
      await tap('Lưu chế biến');
      expect(writes, [1, 1]);
      await tap('Tải lại dữ liệu');
      await tap('Giữ thay đổi');
      expect(find.textContaining('Có thay đổi chưa lưu'), findsOneWidget);
      offline = true;
      await tap('Tải lại dữ liệu');
      await tap('Bỏ thay đổi và tải lại');
      expect(find.textContaining('Có thay đổi chưa lưu'), findsOneWidget);
      offline = false;
      await tap('Tải lại dữ liệu');
      await tap('Bỏ thay đổi và tải lại');
      expect(find.textContaining('Đã chốt 21 suất'), findsOneWidget);
      expect(find.textContaining('Bản chế biến 2'), findsOneWidget);
      expect(find.textContaining('Có thay đổi chưa lưu'), findsNothing);
      expect(writes, [1, 1]);
    },
  );

  for (final code in [
    'STALE_SETTLEMENT',
    'KITCHEN_ACK_REQUIRED',
    'STALE_PREPARATION',
  ]) {
    testWidgets(
      'serving blocks stale retries and protects entered portions on $code',
      (tester) async {
        final repo = FakeSchoolRepository();
        bool acknowledged = code != 'KITCHEN_ACK_REQUIRED';
        String? reloaded;
        repo.handler = (op, ctx, input) async {
          if (op == SchoolOperation.createServing) {
            throw SchoolFailure('Xung đột', status: 409, code: code);
          }
          if (op == SchoolOperation.acknowledgeKitchen) acknowledged = true;
          return result({
            'mealDayId': 'day',
            'date': schoolToday(),
            'sessionType': 'Lunch',
            'snapshotToken': 'fresh',
            'isAcknowledged': acknowledged,
            'appliedTotal': 22,
          });
        };
        final controller = SchoolController(repo, [
          'KITCHEN_STAFF',
        ], () async {});
        addTearDown(controller.dispose);
        await tester.pumpWidget(
          MaterialApp(
            home: ServingEditor(
              controller: controller,
              title: 'A1',
              date: '2026-12-02',
              settledCount: 20,
              onReload: (day) async {
                reloaded = day.text('snapshotToken');
              },
              creation: {...plan, 'preparationRevision': 1},
              dishes: [
                ServingDishDraft('Canh', {
                  ...dish.fields,
                  'servedPortions': 20,
                }),
              ],
            ),
          ),
        );
        await tester.enterText(
          find.widgetWithText(TextField, 'Số suất đã nấu'),
          '20',
        );
        await tester.enterText(
          find.widgetWithText(TextField, 'Số suất phục vụ toàn bữa'),
          '20',
        );
        await tester.tap(find.text('Lưu bản phục vụ'));
        await tester.pumpAndSettle();
        expect(find.text('Lưu bản phục vụ'), findsNothing);
        expect(find.text('Tải lại dữ liệu'), findsOneWidget);
        await tester.binding.handlePopRoute();
        await tester.pumpAndSettle();
        await tester.tap(find.text('Giữ thay đổi'));
        await tester.pumpAndSettle();
        expect(find.text('20'), findsNWidgets(2));
        expect(repo.calls, hasLength(1));
        Future<void> press(Finder item) async {
          await tester.ensureVisible(item);
          await tester.pumpAndSettle();
          await tester.tap(item);
          await tester.pumpAndSettle();
        }

        await press(find.text('Tải lại dữ liệu'));
        await press(find.text('Bỏ thay đổi và tải lại'));
        if (code == 'KITCHEN_ACK_REQUIRED') {
          expect(reloaded, isNull);
          expect(find.text('22 suất'), findsOneWidget);
          await press(find.byType(Checkbox));
          await press(find.text('Xác nhận tiếp nhận'));
          await tester.binding.handlePopRoute();
          await tester.pumpAndSettle();
        }
        expect(reloaded, 'fresh');
        expect(
          repo.calls.where(
            (call) => call.operation == SchoolOperation.createServing,
          ),
          hasLength(1),
        );
      },
    );
  }
}
