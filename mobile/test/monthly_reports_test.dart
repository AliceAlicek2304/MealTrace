import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:mealtrace_mobile/features/school/data/school_repository_impl.dart';
import 'package:mealtrace_mobile/features/school/domain/monthly_report.dart';
import 'package:mealtrace_mobile/features/school/domain/school_models.dart';
import 'package:mealtrace_mobile/features/school/presentation/monthly_report_detail_page.dart';
import 'package:mealtrace_mobile/features/school/presentation/monthly_report_data.dart';
import 'package:mealtrace_mobile/features/school/presentation/monthly_report_forms.dart';
import 'package:mealtrace_mobile/features/school/presentation/monthly_report_page.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_controller.dart';

import 'support/school_fixtures.dart';

const scope = {
  'periodStart': '2026-11-01',
  'periodEnd': '2026-11-30',
  'classIds': [otherId],
  'mealTypes': ['Lunch'],
};
const payload = {
  'completenessStatus': 'INCOMPLETE',
  'issues': [
    {'code': 'NO_APPLICABLE_MEALS'},
  ],
  'projection': {'scope': scope, 'meals': <Object?>[]},
  'totals': {'settledPortions': 0, 'servedDishPortions': 0},
};
const draft = {
  'id': schoolId,
  'version': 1,
  'state': 'DRAFT',
  'inputsHash': 'current-inputs',
  'payload': payload,
};

http.Response jsonResponse(Object value, [int code = 200]) => http.Response(
  jsonEncode(value),
  code,
  headers: {'content-type': 'application/json; charset=utf-8'},
);

SchoolController makeController(
  Future<http.Response> Function(http.Request) handler, {
  List<String> roles = const ['ADMIN'],
  String? inspectorUntil,
}) {
  final repository = SchoolRepositoryImpl(
    MockClient(handler),
    'https://mealtrace.test/api',
    () => 'fixture-token',
  );
  final controller = SchoolController(
    repository,
    roles,
    () async {},
    inspectorUntil: inspectorUntil,
  );
  addTearDown(() {
    controller.dispose();
    repository.dispose();
  });
  return controller;
}

void screenSize(WidgetTester tester, double width) {
  tester.view.devicePixelRatio = 1;
  tester.view.physicalSize = Size(width, 800);
  addTearDown(tester.view.resetPhysicalSize);
  addTearDown(tester.view.resetDevicePixelRatio);
}

void main() {
  test(
    'Recompute cutoff follows the latest meal date rather than month end',
    () {
      final latest = latestMonthlyMealDate([
        SchoolRecord({'date': '2026-11-03'}),
        SchoolRecord({'date': '2026-11-19'}),
        SchoolRecord({'date': 'not-a-date'}),
      ]);
      expect(latest, '2026-11-19');
      expect(latestMonthlyMealDate(const []), isNull);

      final beforeLastMeal = monthlyRecomputeValidationMessage(
        validAt: DateTime.utc(2026, 11, 18, 16, 59),
        knownAt: DateTime.utc(2026, 11, 20, 10),
        reason: 'Đối chiếu lại',
        latestMealDate: latest,
        now: DateTime.utc(2026, 12, 8),
      );
      expect(beforeLastMeal, contains('19/11/2026'));

      expect(
        monthlyRecomputeValidationMessage(
          validAt: DateTime.utc(2026, 11, 18, 17),
          knownAt: DateTime.utc(2026, 11, 20, 10),
          reason: 'Đối chiếu lại',
          latestMealDate: latest,
          now: DateTime.utc(2026, 12, 8),
        ),
        isNull,
      );
    },
  );

  testWidgets('Trace displays serving ID and responsible staff ID', (
    tester,
  ) async {
    screenSize(tester, 390);
    final projection = SchoolRecord({
      'meals': [
        {
          'mealDayId': schoolId,
          'date': '2026-11-19',
          'mealType': 'Lunch',
          'classId': otherId,
          'serving': {
            'servingId': 'serving-123',
            'version': 2,
            'responsibleStaffId': 'staff-456',
            'dishes': <Object?>[],
          },
        },
      ],
    });
    await tester.pumpWidget(
      MaterialApp(
        home: MonthlyReportMealsPage(
          title: 'Truy nguồn',
          projection: projection,
          names: const {},
          trace: true,
        ),
      ),
    );
    await tester.tap(find.text('19/11/2026 · Bữa trưa'));
    await tester.pumpAndSettle();
    expect(find.text('Mã phiên phục vụ · serving-123'), findsOneWidget);
    expect(find.text('Nhân sự phụ trách · staff-456'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  test(
    'Inspector can read scoped reports while staff roles and expired accounts cannot',
    () {
      expect(
        canExecute(
          SchoolOperation.monthlyReportView,
          [],
          inspectorUntil: '2099-12-31',
        ),
        isTrue,
      );
      expect(
        canExecute(
          SchoolOperation.monthlyReportView,
          [],
          inspectorUntil: '2000-01-01',
        ),
        isFalse,
      );
      expect(
        canExecute(SchoolOperation.monthlyReportView, [
          'PARENT',
        ], inspectorUntil: '2099-12-31'),
        isFalse,
      );
      expect(
        canExecute(
          SchoolOperation.monthlyReports,
          [],
          inspectorUntil: '2099-12-31',
        ),
        isFalse,
      );
      expect(
        canExecute(SchoolOperation.approveMonthlyReport, ['TEACHER']),
        isFalse,
      );
      expect(
        canExecute(SchoolOperation.approveMonthlyReport, ['ADMIN']),
        isTrue,
      );
    },
  );

  test(
    'Report references use the configured API identity and preserve the artifact only',
    () {
      final ref = MonthlyReportReference.parse(
        'https://web.test/#/reports?reportId=$schoolId&artifactId=$otherId',
      );
      expect(ref?.query, {
        'id': schoolId,
        'view': 'recomputed',
        'artifactId': otherId,
      });
      expect(
        MonthlyReportReference.parse(
          'https://web.test/#/reports?reportId=$schoolId&artifactId=no',
        ),
        isNull,
      );
      expect(
        reportNutrientTotal(
          SchoolRecord({'roundedTotalIfKnown': 4, 'unknownUses': 1}),
        ),
        isNull,
      );
    },
  );

  for (final width in [320.0, 390.0, 503.0, 768.0]) {
    testWidgets('Admin report cards and filters fit at ${width.toInt()} px', (
      tester,
    ) async {
      screenSize(tester, width);
      final listing = <Uri>[];
      final controller = makeController((request) async {
        if (request.url.path.endsWith('/classes')) {
          return jsonResponse([
            {'id': otherId, 'name': 'Demo B', 'schoolYear': '2026-2027'},
          ]);
        }
        listing.add(request.url);
        return jsonResponse({
          'items': [
            {...scope, ...draft},
          ],
          'total': 1,
          'pageSize': 20,
        });
      });
      await tester.pumpWidget(
        MaterialApp(home: MonthlyReportsPage(school: controller)),
      );
      await tester.pumpAndSettle();
      expect(find.text('Demo B · Bản nháp'), findsOneWidget);
      expect(listing.single.queryParameters, {'page': '1', 'pageSize': '20'});
      final filterMenu = find.text('Báo cáo và bộ lọc');
      if (filterMenu.evaluate().isNotEmpty) {
        await tester.tap(filterMenu);
        await tester.pumpAndSettle();
      }
      await tester.tap(find.text('Bộ lọc'));
      await tester.pumpAndSettle();
      expect(find.text('Bộ lọc báo cáo'), findsOneWidget);
      await tester.tap(find.text('Tất cả trạng thái'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Đã duyệt').last);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Áp dụng'));
      await tester.pumpAndSettle();
      expect(listing.last.queryParameters['state'], 'APPROVED');
      expect(tester.takeException(), isNull);
    });
  }

  testWidgets(
    'Draft preview uses the selected class and an interrupted save retains the same request ID',
    (tester) async {
      screenSize(tester, 390);
      final saves = <Map<String, dynamic>>[];
      final previews = <Object?>[];
      final controller = makeController((request) async {
        if (request.url.path.endsWith('/preview')) {
          previews.add(jsonDecode(request.body));
          return jsonResponse(payload['projection']!);
        }
        final input = jsonDecode(request.body) as Map<String, dynamic>;
        saves.add(input);
        if (saves.length == 1) throw http.ClientException('network fixture');
        return jsonResponse(draft, 201);
      });
      await tester.pumpWidget(
        MaterialApp(
          home: MonthlyReportDraftForm(
            school: controller,
            classes: [
              SchoolRecord({
                'id': otherId,
                'name': 'Demo B',
                'schoolYear': '2026-2027',
              }),
            ],
            creationKeys: {},
          ),
        ),
      );
      await tester.tap(find.text('Chọn lớp (0)'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Demo B'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Xong (1 lớp)'));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Xem trước'));
      await tester.pumpAndSettle();
      expect(find.text('Xem trước · 0 bữa theo lớp'), findsOneWidget);
      expect((previews.single as Map)['classIds'], [otherId]);
      await tester.tap(find.widgetWithText(FilledButton, 'Lưu nháp'));
      await tester.pumpAndSettle();
      expect(find.textContaining('Không kết nối được máy chủ'), findsOneWidget);
      await tester.tap(find.widgetWithText(FilledButton, 'Lưu nháp'));
      await tester.pumpAndSettle();
      expect(saves, hasLength(2));
      expect(saves.first, saves.last);
      expect(
        validMonthlyReportId(saves.first['clientRequestId'] as String),
        isTrue,
      );
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets(
    'Narrow draft review preserves reason and missing-data warning on 422',
    (tester) async {
      screenSize(tester, 320);
      final submitted = <Object?>[];
      final controller = makeController((request) async {
        if (request.url.path.endsWith('/approve')) {
          submitted.add(jsonDecode(request.body));
          return jsonResponse({'code': 'REPORT_SOURCE_INCOMPLETE'}, 422);
        }
        return jsonResponse(draft);
      });
      await tester.pumpWidget(
        MaterialApp(
          home: MonthlyReportDetailPage(
            school: controller,
            reference: const MonthlyReportReference(schoolId),
            names: const {},
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(
        find.text('Không có bữa ăn phù hợp trong kỳ và lớp đã chọn.'),
        findsOneWidget,
      );
      expect(find.text('Suất đã chốt · 0'), findsNothing);
      await tester.tap(find.text('Thao tác báo cáo'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Phê duyệt'));
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextField), 'Đã xem phiếu');
      await tester.tap(find.widgetWithText(FilledButton, 'Phê duyệt'));
      await tester.pumpAndSettle();
      expect(submitted.single, {
        'expectedVersion': 1,
        'inputsHash': 'current-inputs',
        'reason': 'Đã xem phiếu',
      });
      expect(find.text('Đã xem phiếu'), findsOneWidget);
      expect(
        find.textContaining('Báo cáo chưa đủ dữ liệu để phê duyệt'),
        findsOneWidget,
      );
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets('Approval conflict reloads the draft before the next review', (
    tester,
  ) async {
    screenSize(tester, 503);
    var version = 1;
    final sent = <Object?>[];
    final controller = makeController((request) async {
      if (request.url.path.endsWith('/approve')) {
        sent.add(jsonDecode(request.body));
        version = 2;
        return jsonResponse({'code': 'EXPECTED_VERSION_CONFLICT'}, 409);
      }
      return jsonResponse({
        ...draft,
        'version': version,
        'inputsHash': 'inputs-$version',
      });
    });
    await tester.pumpWidget(
      MaterialApp(
        home: MonthlyReportDetailPage(
          school: controller,
          reference: const MonthlyReportReference(schoolId),
          names: const {},
        ),
      ),
    );
    await tester.pumpAndSettle();

    Future<void> review() async {
      final menu = find.text('Thao tác báo cáo');
      if (menu.evaluate().isNotEmpty) {
        await tester.tap(menu);
        await tester.pumpAndSettle();
      }
      await tester.tap(find.text('Phê duyệt'));
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextField), 'Kiểm tra lại');
      await tester.tap(find.widgetWithText(FilledButton, 'Phê duyệt'));
      await tester.pumpAndSettle();
    }

    await review();
    expect(find.text('Bản nháp · Phiên bản 2'), findsOneWidget);
    expect(sent, hasLength(1));
    await review();
    expect(sent, [
      {
        'expectedVersion': 1,
        'inputsHash': 'inputs-1',
        'reason': 'Kiểm tra lại',
      },
      {
        'expectedVersion': 2,
        'inputsHash': 'inputs-2',
        'reason': 'Kiểm tra lại',
      },
    ]);
  });

  testWidgets(
    'Inspector opens an artifact and saves PDF through Android file picker bridge',
    (tester) async {
      screenSize(tester, 390);
      final requests = <Uri>[];
      MethodCall? stored;
      final messenger =
          TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
      const channel = MethodChannel('mealtrace/report_files');
      messenger.setMockMethodCallHandler(channel, (call) async {
        stored = call;
        return true;
      });
      addTearDown(() => messenger.setMockMethodCallHandler(channel, null));
      final controller = makeController(
        (request) async {
          requests.add(request.url);
          if (request.url.path.endsWith('/pdf')) {
            return http.Response.bytes(
              [37, 80, 68, 70],
              200,
              headers: {'content-type': 'application/pdf'},
            );
          }
          final recomputed = request.url.queryParameters['artifactId'] != null;
          return jsonResponse({
            'view': recomputed ? 'RECOMPUTED' : 'AS_APPROVED',
            'payload': payload,
            if (recomputed)
              'comparison': {
                'nutrientDeltas': <Object?>[],
                'inputDifferences': <Object?>[],
              },
          });
        },
        roles: [],
        inspectorUntil: '2099-12-31',
      );
      await tester.pumpWidget(
        MaterialApp(home: MonthlyReportsPage(school: controller)),
      );
      await tester.enterText(
        find.byType(TextField),
        'https://web.test/#/reports?reportId=$schoolId&artifactId=$otherId',
      );
      await tester.tap(find.text('Mở báo cáo'));
      await tester.pumpAndSettle();
      expect(find.text('Bản đã duyệt'), findsOneWidget);
      expect(find.text('Bản tính lại'), findsOneWidget);
      expect(find.text('Tính lại báo cáo'), findsNothing);
      expect(requests.length, 2);
      expect(
        requests.every((url) => url.path == '/api/reports/$schoolId'),
        isTrue,
      );
      final fileMenu = find.text('Truy nguồn và xuất tệp').last;
      await tester.ensureVisible(fileMenu);
      await tester.pumpAndSettle();
      await tester.tap(fileMenu);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Xuất PDF'));
      await tester.pumpAndSettle();
      expect(requests.last.queryParameters, {
        'view': 'recomputed',
        'artifactId': otherId,
      });
      expect(stored?.method, 'save');
      expect(stored?.arguments['mimeType'], 'application/pdf');
      expect(stored?.arguments['name'], 'MealTrace-tinh-lai-$otherId.pdf');
      expect(tester.takeException(), isNull);
    },
  );
}
