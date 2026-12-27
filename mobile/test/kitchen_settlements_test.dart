import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mealtrace_mobile/app/theme.dart';
import 'package:mealtrace_mobile/features/school/domain/school_models.dart';
import 'package:mealtrace_mobile/features/school/presentation/kitchen_settlements_page.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_controller.dart';
import 'support/school_fixtures.dart';

void main() {
  testWidgets('An unavailable settlement is read-only until retry succeeds', (
    tester,
  ) async {
    final repo = FakeSchoolRepository();
    var offline = true;
    repo.handler = (operation, context, input) async {
      if (operation == SchoolOperation.kitchenSettlements && offline) {
        throw const SchoolFailure('Offline');
      }
      return SchoolResult(
        summary: SchoolRecord({}),
        records: [
          SchoolRecord({
            'id': schoolId,
            'mealDayId': schoolId,
            'date': '2026-12-28',
            'mealType': 'Lunch',
            'settledPortions': 0,
            'appliedPortions': 0,
          }),
        ],
      );
    };
    await tester.pumpWidget(
      MaterialApp(
        home: KitchenSettlementsPage(
          repository: repo,
          roles: ['KITCHEN_STAFF'],
          onUnauthorized: () async {},
          today: () => '2026-12-28',
        ),
      ),
    );
    await tester.pumpAndSettle();
    expect(
      tester.widget<ListTile>(find.widgetWithText(ListTile, 'Bữa trưa')).onTap,
      isNull,
    );
    offline = false;
    await tester.tap(find.text('Thiếu bản chốt. Thử tải lại'));
    await tester.pumpAndSettle();
    expect(
      tester
          .widget<ListTile>(find.widgetWithText(ListTile, 'Bữa trưa · 0 suất'))
          .onTap,
      isNotNull,
    );
  });

  testWidgets(
    'Week crosses the year and filters by day, meal and reception without refetching',
    (tester) async {
      final repo = FakeSchoolRepository();
      repo.handler = (operation, context, input) async {
        final calendar = operation == SchoolOperation.kitchenMealDays;
        return SchoolResult(
          summary: SchoolRecord({}),
          records: calendar
              ? [
                  SchoolRecord({
                    'id': schoolId,
                    'date': '2026-12-28',
                    'mealType': 'Breakfast',
                    'settledPortions': 0,
                  }),
                  SchoolRecord({
                    'id': otherId,
                    'date': '2026-12-28',
                    'mealType': 'Lunch',
                    'settledPortions': 28,
                  }),
                  SchoolRecord({
                    'date': '2026-12-29',
                    'mealType': 'AfternoonSnack',
                  }),
                  SchoolRecord({
                    'date': '2026-12-30',
                    'mealType': 'Cancelled',
                    'isCancelled': true,
                    'settledPortions': 12,
                  }),
                ]
              : [
                  SchoolRecord({
                    'mealDayId': otherId,
                    'date': '2026-12-28',
                    'isAcknowledged': true,
                    'appliedPortions': 28,
                    'originalPortions': 28,
                  }),
                  SchoolRecord({
                    'mealDayId': schoolId,
                    'date': '2026-12-28',
                    'isAcknowledged': false,
                    'appliedPortions': 0,
                    'originalPortions': 0,
                  }),
                ],
        );
      };
      await tester.pumpWidget(
        MaterialApp(
          theme: mealTraceTheme,
          home: KitchenSettlementsPage(
            repository: repo,
            roles: ['KITCHEN_STAFF'],
            onUnauthorized: () async {},
            today: () => '2027-01-03',
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(repo.calls.first.input, {
        'from': '2026-12-28',
        'to': '2027-01-03',
      });
      expect(repo.calls.last.input['date'], '2026-12-28');
      expect(find.text('Bữa sáng · 0 suất'), findsOneWidget);
      expect(find.text('Bữa trưa · 28 suất'), findsOneWidget);
      expect(find.text('Đã tiếp nhận · Chỉ xem'), findsOneWidget);
      expect(find.text('Cancelled'), findsNothing);
      await tester.tap(find.text('T3\n29'));
      await tester.pumpAndSettle();
      expect(find.text('Bữa sáng · 0 suất'), findsNothing);
      expect(find.text('Chưa chốt'), findsOneWidget);
      expect(
        tester.widget<ListTile>(find.widgetWithText(ListTile, 'Bữa phụ')).onTap,
        isNull,
      );
      await tester.tap(find.text('Xóa lọc'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Tất cả bữa').first);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Bữa sáng').last);
      await tester.pumpAndSettle();
      expect(find.text('Bữa sáng · 0 suất'), findsOneWidget);
      expect(find.text('Bữa trưa · 28 suất'), findsNothing);
      await tester.tap(find.text('Trạng thái').first);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Đã tiếp nhận').last);
      await tester.pumpAndSettle();
      expect(find.text('Bữa sáng · 0 suất'), findsNothing);
      expect(repo.calls, hasLength(2));
      await tester.tap(find.byTooltip('Tuần sau'));
      await tester.pumpAndSettle();
      expect(repo.calls.last.input, {'from': '2027-01-04', 'to': '2027-01-10'});
      await tester.tap(find.text('Tuần này'));
      await tester.pumpAndSettle();
      expect(find.text('28/12/2026 – 03/01/2027'), findsOneWidget);
    },
  );

  for (final change in [
    'none',
    'extra',
    'replacement',
    'server',
    'network',
    'poll',
    'whole',
  ]) {
    testWidgets(
      'Kitchen explicitly confirms closing pending requests in the selected scope: $change',
      (tester) async {
        final repo = FakeSchoolRepository();
        final writes = <Map<String, Object?>>[];
        const date = '2026-12-28';
        var changed = false;
        final whole = change == 'whole';
        repo.handler = (operation, context, input) async {
          if (operation == SchoolOperation.amendments) {
            if (changed && change == 'network') {
              throw const SchoolFailure('Mất kết nối');
            }
            expect(input['classId'], schoolId);
            final ids = [
              'a',
              if (changed && change == 'replacement') 'c' else 'b',
              if (changed && (change == 'extra' || change == 'poll' || whole))
                'c',
            ];
            return SchoolResult(
              summary: SchoolRecord({
                'classId': schoolId,
                'page': 1,
                'total': ids.length,
                'pageSize': 25,
              }),
              records: [
                for (final id in ids)
                  SchoolRecord({'id': id, 'status': 'PENDING'}),
              ],
            );
          }
          if (operation == SchoolOperation.lockPreparation) {
            writes.add(input);
            if (input['confirmClosePendingAmendments'] == false) {
              throw const SchoolFailure(
                'Chờ duyệt',
                status: 409,
                code: 'PENDING_AMENDMENTS_EXIST',
                pendingCount: 2,
              );
            }
            if (change == 'server') {
              throw const SchoolFailure(
                'Changed',
                status: 409,
                code: 'PENDING_AMENDMENTS_CHANGED',
                pendingCount: 2,
              );
            }
            return SchoolResult(
              summary: SchoolRecord({'expiredAmendmentCount': 2}),
              records: [],
            );
          }
          return SchoolResult(
            summary: SchoolRecord({
              'date': date,
              'pendingAmendmentCount':
                  changed && (change == 'extra' || change == 'poll' || whole)
                  ? 3
                  : 2,
              'snapshotToken': 'a' * 64,
              'isAcknowledged': true,
              'publishedMenu': {
                'version': 2,
                'dishes': ['Canh bí đỏ'],
              },
              'isPreparationLocked': writes.length == 2,
              'classDiffs': [
                {
                  'classId': schoolId,
                  'className': 'A1',
                  'isPreparationLocked': writes.length == 2,
                },
              ],
            }),
            records: [],
          );
        };
        await tester.pumpWidget(
          MaterialApp(
            home: KitchenSettlementDetailPage(
              repository: repo,
              roles: ['KITCHEN_STAFF'],
              onUnauthorized: () async {},
              today: () => date,
              day: SchoolRecord({
                'date': date,
                'mealDayId': schoolId,
                'sessionType': 'Lunch',
              }),
            ),
          ),
        );
        await tester.pumpAndSettle();
        expect(find.textContaining('Canh bí đỏ'), findsOneWidget);
        final start = find.text(
          whole ? 'Bắt đầu chế biến tất cả lớp' : 'Bắt đầu chế biến lớp này',
        );
        await tester.ensureVisible(start);
        await tester.tap(start);
        await tester.pumpAndSettle();
        expect(writes, isEmpty);
        await tester.tap(find.text('Khóa chế biến'));
        await tester.pumpAndSettle();
        expect(writes.single, {
          if (!whole) 'classId': schoolId,
          'snapshotToken': 'a' * 64,
          'confirmClosePendingAmendments': false,
        });
        changed = change != 'none';
        if (change == 'poll') {
          await tester.pump(const Duration(seconds: 16));
          await tester.pumpAndSettle();
          expect(find.text('Đóng yêu cầu và khóa chế biến'), findsNothing);
          expect(writes, hasLength(1));
          return;
        }
        await tester.tap(find.text('Đóng yêu cầu và khóa chế biến'));
        await tester.pumpAndSettle();
        if (change == 'server') {
          expect(writes, hasLength(2));
          expect(writes.last['expectedPendingAmendmentIds'], ['a', 'b']);
          expect(find.textContaining('Hãy đối chiếu lại'), findsOneWidget);
          expect(find.text('Đóng yêu cầu và khóa chế biến'), findsNothing);
          return;
        }
        if (changed) {
          expect(writes, hasLength(1));
          expect(find.text('Đóng yêu cầu và khóa chế biến'), findsNothing);
          return;
        }
        expect(writes.last, {
          ...writes.first,
          'confirmClosePendingAmendments': true,
          'expectedPendingAmendmentIds': ['a', 'b'],
        });
        expect(find.text('Đã khóa chế biến tất cả lớp.'), findsOneWidget);
      },
    );
  }
  testWidgets('Kitchen cannot submit a reviewed snapshot after midnight', (
    tester,
  ) async {
    var today = '2026-12-31';
    final repo = FakeSchoolRepository();
    repo.handler = (operation, context, input) async => SchoolResult(
      summary: SchoolRecord({'date': today, 'snapshotToken': 'a' * 64}),
      records: [],
    );
    await tester.pumpWidget(
      MaterialApp(
        home: KitchenSettlementDetailPage(
          repository: repo,
          roles: ['KITCHEN_STAFF'],
          onUnauthorized: () async {},
          today: () => today,
          day: SchoolRecord({
            'date': today,
            'mealDayId': schoolId,
            'sessionType': 'Lunch',
          }),
        ),
      ),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byType(CheckboxListTile));
    await tester.pumpAndSettle();
    today = '2027-01-01';
    await tester.tap(find.text('Xác nhận tiếp nhận'));
    await tester.pumpAndSettle();
    expect(find.text('Xác nhận tiếp nhận'), findsNothing);
    expect(
      repo.calls.any(
        (call) => call.operation == SchoolOperation.acknowledgeKitchen,
      ),
      isFalse,
    );
  });

  for (final date in ['2000-01-01', '2099-12-31']) {
    testWidgets('Kitchen can only read a settlement outside today ($date)', (
      tester,
    ) async {
      final repo = FakeSchoolRepository();
      repo.handler = (operation, context, input) async => SchoolResult(
        summary: SchoolRecord({'date': date, 'snapshotToken': 'a' * 64}),
        records: [],
      );
      await tester.pumpWidget(
        MaterialApp(
          home: KitchenSettlementDetailPage(
            repository: repo,
            roles: ['KITCHEN_STAFF'],
            onUnauthorized: () async {},
            day: SchoolRecord({
              'mealDayId': schoolId,
              'date': date,
              'sessionType': 'Lunch',
            }),
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text('Lịch sử tiếp nhận · 0'), findsOneWidget);
      expect(find.text('Xác nhận tiếp nhận'), findsNothing);
      expect(find.byType(CheckboxListTile), findsNothing);
      expect(find.byType(TextField), findsNothing);
    });
  }
  testWidgets(
    'Admin reads the snapshot and history without reception controls',
    (tester) async {
      final repo = FakeSchoolRepository();
      repo.handler = (operation, context, input) async => SchoolResult(
        summary: SchoolRecord(
          operation == SchoolOperation.kitchenDiff
              ? {
                  'snapshotToken': 'a' * 64,
                  'appliedTotal': 30,
                  'originalTotal': 30,
                  'isAcknowledged': false,
                  'classDiffs': <Object?>[],
                }
              : {},
        ),
        records: [],
      );
      await tester.pumpWidget(
        MaterialApp(
          theme: mealTraceTheme,
          home: KitchenSettlementDetailPage(
            repository: repo,
            roles: ['ADMIN'],
            onUnauthorized: () async {},
            day: SchoolRecord({
              'mealDayId': schoolId,
              'date': '2026-10-20',
              'sessionType': 'Bữa trưa',
            }),
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text('30 suất'), findsOneWidget);
      expect(find.text('Lịch sử tiếp nhận · 0'), findsOneWidget);
      expect(find.byType(CheckboxListTile), findsNothing);
      expect(find.byType(TextField), findsNothing);
      expect(find.text('Xác nhận tiếp nhận'), findsNothing);
      final controller = SchoolController(repo, ['ADMIN'], () async {});
      addTearDown(controller.dispose);
      await expectLater(
        controller.execute(SchoolOperation.acknowledgeKitchen),
        throwsA(
          isA<SchoolFailure>().having((error) => error.status, 'status', 403),
        ),
      );
      expect(
        repo.calls.any(
          (call) => call.operation == SchoolOperation.acknowledgeKitchen,
        ),
        isFalse,
      );
    },
  );
  for (final width in [320.0, 390.0, 768.0]) {
    testWidgets(
      'Kitchen confirms a reviewed snapshot and sees history at $width',
      (tester) async {
        tester.view.physicalSize = Size(width, 900);
        tester.view.devicePixelRatio = 1;
        addTearDown(tester.view.resetPhysicalSize);
        addTearDown(tester.view.resetDevicePixelRatio);
        var saved = false;
        final token = 'a' * 64;
        final repo = FakeSchoolRepository();
        repo.handler = (operation, context, input) async {
          if (operation == SchoolOperation.acknowledgeKitchen) {
            expect(context, {'id': schoolId});
            expect(input['snapshotToken'], token);
            saved = true;
          }
          if (operation == SchoolOperation.kitchenMealDays) {
            return SchoolResult(
              summary: SchoolRecord({}),
              records: [
                SchoolRecord({
                  'id': schoolId,
                  'date': '2026-10-19',
                  'mealType': 'Lunch',
                  'settledPortions': 32,
                }),
              ],
            );
          }
          if (operation == SchoolOperation.kitchenSettlements) {
            return SchoolResult(
              summary: SchoolRecord({'total': 1}),
              records: [
                SchoolRecord({
                  'mealDayId': schoolId,
                  'date': '2026-10-19',
                  'sessionType': 'Bữa trưa',
                  'appliedPortions': 32,
                  'originalPortions': 30,
                  'isAcknowledged': saved,
                }),
              ],
            );
          }
          if (operation == SchoolOperation.kitchenDiff) {
            return SchoolResult(
              summary: SchoolRecord({
                'date': '2026-10-19',
                'snapshotToken': token,
                'appliedTotal': 32,
                'originalTotal': 30,
                'totalDiff': 2,
                'isAcknowledged': saved,
                'classDiffs': [
                  {
                    'classId': otherId,
                    'className': 'A3',
                    'originalCount': 30,
                    'appliedCount': 32,
                    'currentVersion': 2,
                    'kitchenAdjustment': 2,
                    'hasCompleteRoster': false,
                  },
                ],
              }),
              records: [],
            );
          }
          if (operation == SchoolOperation.kitchenHistory && saved) {
            return SchoolResult(
              summary: SchoolRecord({}),
              records: [
                SchoolRecord({
                  'portionsCount': 32,
                  'acknowledgedByName': 'Bếp A',
                  'acknowledgedAt': '2026-10-19T01:00:00Z',
                  'snapshotToken': token,
                }),
              ],
            );
          }
          return SchoolResult(summary: SchoolRecord({}), records: []);
        };
        await tester.pumpWidget(
          MaterialApp(
            theme: mealTraceTheme,
            home: KitchenSettlementsPage(
              today: () => '2026-10-19',
              repository: repo,
              roles: ['KITCHEN_STAFF'],
              onUnauthorized: () async {},
            ),
          ),
        );
        await tester.pumpAndSettle();
        await tester.tap(find.text('Bữa trưa · 32 suất'));
        await tester.pumpAndSettle();
        expect(
          find.text('Chưa đủ dữ liệu lịch sử để đối chiếu trẻ'),
          findsOneWidget,
        );
        final button = find.widgetWithText(FilledButton, 'Xác nhận tiếp nhận');
        expect(tester.widget<FilledButton>(button).onPressed, isNull);
        await tester.ensureVisible(find.byType(CheckboxListTile));
        await tester.tap(find.byType(CheckboxListTile));
        await tester.pumpAndSettle();
        await tester.ensureVisible(button);
        tester.view.viewInsets = const FakeViewPadding(bottom: 300);
        addTearDown(tester.view.resetViewInsets);
        await tester.pumpAndSettle();
        expect(tester.getRect(button).bottom, lessThanOrEqualTo(600));
        await tester.tap(button);
        await tester.pumpAndSettle();
        tester.view.resetViewInsets();
        await tester.pumpAndSettle();
        expect(
          find.text('Bếp đã tiếp nhận bản suất hiện hành.'),
          findsOneWidget,
        );
        expect(
          repo.calls
              .where(
                (call) => call.operation == SchoolOperation.acknowledgeKitchen,
              )
              .length,
          1,
        );
        await Scrollable.ensureVisible(
          tester.element(find.text('Lịch sử tiếp nhận · 1')),
          alignment: .3,
        );
        await tester.pumpAndSettle();
        await tester.tap(find.text('Lịch sử tiếp nhận · 1'));
        await tester.pumpAndSettle();
        expect(find.text('32 suất · Bếp A'), findsOneWidget);
        expect(tester.takeException(), isNull);
      },
    );
  }
  test('Kitchen endpoints are denied to teachers and parents', () {
    expect(
      canExecute(SchoolOperation.acknowledgeKitchen, [
        'ADMIN',
        'KITCHEN_STAFF',
      ]),
      isFalse,
    );
    for (final operation in [
      SchoolOperation.kitchenMealDays,
      SchoolOperation.kitchenSettlements,
      SchoolOperation.kitchenDiff,
      SchoolOperation.kitchenHistory,
      SchoolOperation.acknowledgeKitchen,
      SchoolOperation.lockPreparation,
    ]) {
      expect(
        canExecute(operation, ['ADMIN']),
        operation != SchoolOperation.acknowledgeKitchen &&
            operation != SchoolOperation.lockPreparation,
      );
      expect(canExecute(operation, ['KITCHEN_STAFF']), isTrue);
      expect(canExecute(operation, ['TEACHER']), isFalse);
      expect(canExecute(operation, ['PARENT']), isFalse);
    }
  });
}
