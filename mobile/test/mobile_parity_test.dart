import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mealtrace_mobile/app/theme.dart';
import 'package:mealtrace_mobile/features/school/domain/school_models.dart';
import 'package:mealtrace_mobile/features/school/presentation/monthly_report_forms.dart';
import 'package:mealtrace_mobile/features/school/presentation/parent_menus_page.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_controller.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_page.dart';

import 'support/school_fixtures.dart';

void main() {
  testWidgets(
    'Teacher sees the amended count and the need for kitchen acknowledgement',
    (tester) async {
      final repo = FakeSchoolRepository();
      repo.handler = (op, context, input) async => SchoolResult(
        summary: SchoolRecord({
          'className': 'A1',
          'current': {'version': 2, 'count': 30},
          'kitchenStatus': {
            'isCurrentAcknowledged': false,
            'lastAcknowledgedAt': '2026-12-28T02:00:00Z',
          },
        }),
        records: [],
      );
      await tester.pumpWidget(
        MaterialApp(
          home: SchoolPage(
            operation: SchoolOperation.amendments,
            title: 'Điều chỉnh',
            repository: repo,
            roles: const ['TEACHER'],
            onUnauthorized: () async {},
            contextValues: const {'dayId': otherId, 'classId': schoolId},
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text('A1 · Bản 2 · 30 suất'), findsOneWidget);
      expect(find.text('Đang chờ bếp tiếp nhận lại bản mới.'), findsOneWidget);
    },
  );

  test('Parent can open their child features without staff permissions', () {
    for (final operation in [
      SchoolOperation.children,
      SchoolOperation.parentMenus,
      SchoolOperation.parentLinks,
      SchoolOperation.createParentLink,
      SchoolOperation.cancelParentLink,
      SchoolOperation.parentLinkClasses,
      SchoolOperation.parentPhotos,
      SchoolOperation.parentPhotoContent,
    ]) {
      expect(canExecute(operation, ['PARENT']), isTrue, reason: '$operation');
      expect(canExecute(operation, ['ADMIN']), isFalse, reason: '$operation');
      expect(canExecute(operation, ['TEACHER']), isFalse, reason: '$operation');
    }
  });

  for (final width in [320.0, 390.0, 768.0]) {
    testWidgets('Parent can request past menus at $width px', (tester) async {
      tester.view.physicalSize = Size(width, 900);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final repo = FakeSchoolRepository();
      repo.handler = (op, context, input) async =>
          op == SchoolOperation.children
          ? SchoolResult(
              summary: SchoolRecord({}),
              records: [
                SchoolRecord({'studentId': schoolId, 'fullName': 'Nguyễn An'}),
              ],
            )
          : SchoolResult(summary: SchoolRecord({}), records: []);
      final school = SchoolController(repo, ['PARENT'], () async {});
      addTearDown(school.dispose);
      await tester.pumpWidget(
        MaterialApp(
          theme: mealTraceTheme,
          home: ParentMenusPage(controller: school),
        ),
      );
      await tester.pumpAndSettle();
      final today = DateTime.parse('${schoolToday()}T00:00:00Z');
      String day(DateTime value) => value.toIso8601String().substring(0, 10);
      await tester.tap(find.text('Tuần trước'));
      await tester.pumpAndSettle();
      var call = repo.calls.last;
      expect(call.operation, SchoolOperation.parentMenus);
      expect(call.context['studentId'], schoolId);
      final monday = today.subtract(Duration(days: today.weekday - 1));
      expect(call.input['from'], day(monday.subtract(const Duration(days: 7))));
      expect(call.input['to'], day(monday.subtract(const Duration(days: 1))));
      await tester.tap(find.text('7 ngày gần đây'));
      await tester.pumpAndSettle();
      call = repo.calls.last;
      expect(call.input['from'], day(today.subtract(const Duration(days: 6))));
      expect(call.input['to'], day(today));
      expect(tester.takeException(), isNull);
      await tester.pumpWidget(const SizedBox());
    });

    testWidgets(
      'Teacher opens amendment form with current class snapshot at $width px',
      (tester) async {
        tester.view.physicalSize = Size(width, 900);
        tester.view.devicePixelRatio = 1;
        addTearDown(tester.view.resetPhysicalSize);
        addTearDown(tester.view.resetDevicePixelRatio);
        final repo = FakeSchoolRepository();
        await tester.pumpWidget(
          MaterialApp(
            theme: mealTraceTheme,
            home: SchoolPage(
              operation: SchoolOperation.portions,
              title: 'Suất ăn',
              repository: repo,
              roles: const ['TEACHER'],
              onUnauthorized: () async {},
              contextValues: const {'dayId': otherId},
            ),
          ),
        );
        await tester.pumpAndSettle();
        await Scrollable.ensureVisible(
          tester.element(find.byType(PopupMenuButton<int>).last),
          alignment: 0.5,
        );
        await tester.pumpAndSettle();
        await tester.tap(find.byType(PopupMenuButton<int>).last);
        await tester.pumpAndSettle();
        await tester.ensureVisible(find.text('Tạo yêu cầu điều chỉnh'));
        await tester.tap(find.text('Tạo yêu cầu điều chỉnh'));
        await tester.pumpAndSettle();
        final call = repo.calls.last;
        expect(call.operation, SchoolOperation.amendments);
        expect(call.context['dayId'], otherId);
        expect(call.context['classId'], schoolId);
        await tester.tap(find.byType(FloatingActionButton));
        await tester.pumpAndSettle();
        expect(find.textContaining('Chọn trẻ thay đổi'), findsOneWidget);
        expect(
          repo.calls.any(
            (call) => call.operation == SchoolOperation.reviewAmendment,
          ),
          isFalse,
        );
        expect(tester.takeException(), isNull);
        await tester.pumpWidget(const SizedBox());
      },
    );
  }

  testWidgets(
    'Recompute defaults cover the last approved meal and submit UTC times',
    (tester) async {
      Map<String, String>? sent;
      await tester.pumpWidget(
        MaterialApp(
          home: MonthlyRecomputeForm(
            latestMealDate: '2026-11-30',
            submit: (valid, known, reason) async {
              sent = {'valid': valid, 'known': known, 'reason': reason};
              return schoolId;
            },
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.textContaining('30/11/2026'), findsWidgets);
      expect(find.text('Chưa chọn'), findsNothing);
      await tester.enterText(find.byType(TextField), 'Đối chiếu dữ liệu mới');
      await tester.tap(find.widgetWithText(FilledButton, 'Tạo bản tính lại'));
      await tester.pumpAndSettle();
      expect(
        DateTime.parse(sent!['valid']!),
        DateTime.utc(2026, 11, 30, 16, 59),
      );
      expect(
        DateTime.parse(sent!['known']!).isAfter(DateTime.now().toUtc()),
        isFalse,
      );
      expect(sent!['reason'], 'Đối chiếu dữ liệu mới');
      expect(tester.takeException(), isNull);
    },
  );
}
