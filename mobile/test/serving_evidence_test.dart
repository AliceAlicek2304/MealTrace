import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:crypto/crypto.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:mealtrace_mobile/features/school/data/school_repository_impl.dart';
import 'package:mealtrace_mobile/features/school/data/serving_device_store.dart';
import 'package:mealtrace_mobile/features/school/domain/school_models.dart';
import 'package:mealtrace_mobile/features/school/domain/serving_draft.dart';
import 'package:mealtrace_mobile/features/school/domain/serving_evidence.dart';
import 'package:mealtrace_mobile/features/school/presentation/photo_sync_controller.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_controller.dart';
import 'package:mealtrace_mobile/features/school/presentation/serving_editor.dart';

const servingId = '3e736a80-6274-4819-a4e5-ff6dc146bb41';
const versionId = '75f869d0-a069-45fb-bd37-d2309aaa3135';
const photoId = '6be085df-2979-4bbd-8e35-76fb49f68798';
const serverId = '08f1edce-dcac-4ae1-89ee-6be8b793413c';

http.Response json(Object body, [int status = 200]) => http.Response(
  jsonEncode(body),
  status,
  headers: {'content-type': 'application/json'},
);

void main() {
  test(
    'a lost upload response survives restart and replays the same photo',
    () async {
      final directory = await Directory.systemTemp.createTemp(
        'mealtrace-evidence-test-',
      );
      addTearDown(() => directory.delete(recursive: true));
      final root = Future.value(directory);
      final bytes = Uint8List.fromList([255, 216, 255, 217]);
      final capture = DateTime.parse('2026-12-02T11:30:00+07:00');
      final photo = EvidencePhoto(
        id: photoId,
        servingId: servingId,
        versionId: versionId,
        capturedAt: capture,
        sha256: sha256.convert(bytes).toString(),
        contentType: 'image/jpeg',
      );
      final payloads = <String>[];
      final repository = SchoolRepositoryImpl(
        MockClient((request) async {
          expect(request.url.path, '/api/kitchen/servings/$servingId/photos');
          expect(request.headers['Authorization'], 'Bearer fixture-session');
          expect(
            request.headers['Content-Type'],
            startsWith('multipart/form-data;'),
          );
          final metadata = String.fromCharCodes(request.bodyBytes)
              .split('\r\n')
              .firstWhere((line) => line.startsWith('{"clientPhotoId"'));
          payloads.add(metadata);
          if (payloads.length == 1) throw http.ClientException('Response lost');
          return json({
            'id': serverId,
            'clientPhotoId': photoId,
            'servingVersionId': versionId,
            'syncState': 'SYNCED',
            'reviewState': 'PENDING_REVIEW',
          });
        }),
        'https://mealtrace.test/api',
        () => 'fixture-session',
      );
      final school = SchoolController(repository, [
        'KITCHEN_STAFF',
      ], () async {});
      addTearDown(repository.dispose);
      addTearDown(school.dispose);
      final firstStore = FileServingDeviceStore(
        'school-A|staff-A',
        directory: root,
      );
      await firstStore.addPhoto(photo, bytes);
      final beforeRestart = PhotoSyncController(firstStore, school, () => true);
      await beforeRestart.sync();
      expect((await firstStore.photos()).single.sync, PhotoSync.retry);
      beforeRestart.dispose();

      final isolated = FileServingDeviceStore(
        'school-A|staff-B',
        directory: root,
      );
      expect(await isolated.photos(), isEmpty);
      final afterRestart = FileServingDeviceStore(
        'school-A|staff-A',
        directory: root,
      );
      expect((await afterRestart.photos()).single.capturedAt, capture.toUtc());
      expect(await afterRestart.bytes(photo.id), bytes);
      final sync = PhotoSyncController(afterRestart, school, () => true);
      addTearDown(sync.dispose);
      await sync.sync(retryNow: true);
      expect(payloads, hasLength(2));
      expect(payloads.first, payloads.last);
      expect(jsonDecode(payloads.last), photo.metadata);
      expect(sync.photos.single.serverId, serverId);
      expect(sync.photos.single.sync, PhotoSync.synced);
      expect(sync.photos.single.reviewState, 'PENDING_REVIEW');
      await expectLater(
        afterRestart.bytes(photo.id),
        throwsA(isA<SchoolFailure>()),
      );
    },
  );

  test(
    'parent uses the selected student route and cannot retain a forbidden image',
    () async {
      var authorized = true;
      final repository = SchoolRepositoryImpl(
        MockClient((request) async {
          expect(
            request.url.path,
            '/api/parent/students/child-a/photos/$photoId/content',
          );
          expect(request.headers['Authorization'], 'Bearer fixture-session');
          return authorized
              ? http.Response.bytes(
                  [255, 216, 255],
                  200,
                  headers: {'content-type': 'image/jpeg'},
                )
              : http.Response('', 403);
        }),
        'https://mealtrace.test/api',
        () => 'fixture-session',
      );
      addTearDown(repository.dispose);
      final parent = SchoolController(repository, ['PARENT'], () async {});
      addTearDown(parent.dispose);
      Future<SchoolResult> content() => parent.execute(
        SchoolOperation.parentPhotoContent,
        context: {'studentId': 'child-a', 'photoId': photoId},
      );
      expect((await content()).bytes, [255, 216, 255]);
      authorized = false;
      await expectLater(
        content(),
        throwsA(
          isA<SchoolFailure>().having((error) => error.status, 'status', 403),
        ),
      );
      expect(
        canExecute(SchoolOperation.uploadServingPhoto, ['PARENT']),
        isFalse,
      );
      expect(
        canExecute(SchoolOperation.createServing, ['ADMIN', 'KITCHEN_STAFF']),
        isFalse,
      );
    },
  );

  testWidgets(
    'kitchen allocates 600 g and 400 g from two eligible receipts at 320 px',
    (tester) async {
      tester.view.devicePixelRatio = 1;
      tester.view.physicalSize = const Size(320, 720);
      addTearDown(tester.view.resetDevicePixelRatio);
      addTearDown(tester.view.resetPhysicalSize);
      Map<String, Object?>? posted;
      final keys = <Object?>[];
      final repository = SchoolRepositoryImpl(
        MockClient((request) async {
          switch (request.url.path) {
            case '/api/kitchen/ingredients':
              return json({
                'items': [
                  {'id': 'egg', 'name': 'Trứng', 'unit': 'g'},
                ],
                'total': 1,
                'pageSize': 20,
              });
            case '/api/kitchen/ingredient-source-entries':
              expect(request.url.queryParameters['ingredientId'], 'egg');
              expect(request.url.queryParameters['to'], '2026-12-02');
              return json({
                'items': [
                  {
                    'versionId': 'ref-A',
                    'supplierName': 'Nguồn A',
                    'unit': 'kg',
                    'quantity': 1,
                    'referenceDate': '2026-12-02',
                  },
                  {
                    'versionId': 'ref-B',
                    'supplierName': 'Nguồn B',
                    'unit': 'g',
                    'quantity': 500,
                    'referenceDate': '2026-12-02',
                  },
                  {
                    'versionId': 'ref-C',
                    'supplierName': 'Nguồn thể tích',
                    'unit': 'ml',
                    'quantity': 500,
                    'referenceDate': '2026-12-02',
                  },
                ],
                'total': 3,
                'pageSize': 20,
              });
            case '/api/kitchen/servings':
              final payload = jsonDecode(request.body) as Map<String, Object?>;
              keys.add(payload['clientRequestId']);
              if (keys.length == 1) throw http.ClientException('Response lost');
              posted = payload;
              return json({
                'id': servingId,
                'versionId': versionId,
                'version': 1,
              }, 201);
            default:
              throw StateError(request.url.path);
          }
        }),
        'https://mealtrace.test/api',
        () => 'fixture-session',
      );
      final school = SchoolController(repository, [
        'KITCHEN_STAFF',
      ], () async {});
      addTearDown(repository.dispose);
      addTearDown(school.dispose);
      await tester.pumpWidget(
        MaterialApp(
          home: ServingEditor(
            controller: school,
            title: 'A1 · Bữa trưa',
            date: '2026-12-02',
            creation: {
              'mealDayId': 'day',
              'classId': 'class',
              'menuVersionId': 'menu',
              'settlementId': 'settlement',
              'snapshotToken': 'snapshot',
            },
            settledCount: 20,
            dishes: const [
              ServingDishDraft('Trứng hấp', {
                'plannedRecipeVersionId': 'recipe',
                'actualRecipeVersionId': 'recipe',
              }),
            ],
          ),
        ),
      );
      Future<void> tap(String label) async {
        await tester.pumpAndSettle();
        final finder = find.text(label);
        if (finder.evaluate().isEmpty) {
          await tester.scrollUntilVisible(
            finder,
            140,
            scrollable: find.byType(Scrollable).first,
          );
        }
        await tester.ensureVisible(finder);
        await tester.pumpAndSettle();
        await tester.tap(finder);
        await tester.pumpAndSettle();
      }

      await tester.enterText(
        find.widgetWithText(TextField, 'Số suất đã nấu'),
        '20',
      );
      await tester.enterText(
        find.widgetWithText(TextField, 'Số suất phục vụ toàn bữa'),
        '20',
      );
      await tap('Trứng hấp');
      await tester.enterText(find.byType(TextField).first, '20');
      await tap('Thêm nguyên liệu');
      await tap('Chọn nguyên liệu');
      await tap('Trứng');
      await tester.enterText(find.byType(TextField).first, '1000');
      await tap('Thêm phiếu nguồn');
      expect(find.text('Nguồn thể tích'), findsNothing);
      await tap('Nguồn A');
      await tester.enterText(
        find.widgetWithText(TextField, 'Phiếu 1 (g)'),
        '600',
      );
      await tap('Thêm phiếu nguồn');
      await tap('Nguồn B');
      await tester.enterText(
        find.widgetWithText(TextField, 'Phiếu 2 (g)'),
        '400',
      );
      await tap('Lưu nguyên liệu');
      await tap('Lưu món');
      await tap('Lưu bản phục vụ');
      await tap('Lưu bản phục vụ');
      expect(tester.takeException(), isNull);
      expect(keys, hasLength(2));
      expect(keys.first, keys.last);
      expect(posted?['cookedPortions'], 20);
      expect(posted?['mealServedPortions'], 20);
      expect(posted?['confirmClosePendingAmendments'], isFalse);
      expect(posted?['dishes'], [
        {
          'plannedRecipeVersionId': 'recipe',
          'actualRecipeVersionId': 'recipe',
          'servedPortions': 20,
          'substitutionReason': null,
          'ingredients': [
            {
              'ingredientId': 'egg',
              'nutrientVersionId': null,
              'quantity': 1000,
              'unit': 'g',
              'weightBasis': 'gross',
              'allocations': [
                {'sourceEntryVersionId': 'ref-A', 'quantity': 600, 'unit': 'g'},
                {'sourceEntryVersionId': 'ref-B', 'quantity': 400, 'unit': 'g'},
              ],
              'sourceGap': null,
            },
          ],
        },
      ]);
    },
  );

  testWidgets(
    'zero portions require a reason and remain distinct from untouched dishes',
    (tester) async {
      Map<String, dynamic>? posted;
      final repo = SchoolRepositoryImpl(
        MockClient((request) async {
          posted = jsonDecode(request.body) as Map<String, dynamic>;
          return json({
            'id': servingId,
            'version': 1,
            'versionId': versionId,
          }, 201);
        }),
        'https://mealtrace.test/api',
        () => 'fixture-session',
      );
      final school = SchoolController(repo, ['KITCHEN_STAFF'], () async {});
      addTearDown(repo.dispose);
      addTearDown(school.dispose);
      await tester.pumpWidget(
        MaterialApp(
          home: ServingEditor(
            controller: school,
            title: 'A1',
            date: '2026-12-02',
            settledCount: 20,
            creation: {
              'mealDayId': serverId,
              'classId': photoId,
              'settlementId': versionId,
              'snapshotToken': 'a' * 64,
            },
            dishes: const [
              ServingDishDraft('Canh', {
                'plannedRecipeVersionId': 'a',
                'actualRecipeVersionId': 'a',
                'servedPortions': 0,
                'dishCookedPortions': 20,
              }),
              ServingDishDraft('Cơm', {
                'plannedRecipeVersionId': 'b',
                'actualRecipeVersionId': 'b',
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
        '0',
      );
      await tester.tap(find.text('Lưu bản phục vụ'));
      await tester.pumpAndSettle();
      expect(find.textContaining('Nhập lý do chênh lệch'), findsOneWidget);
      expect(posted, isNull);
      await tester.enterText(
        find.widgetWithText(TextField, 'Lý do chênh lệch'),
        'Hủy bữa sau khi nấu',
      );
      await tester.tap(find.text('Lưu bản phục vụ'));
      await tester.pumpAndSettle();
      expect(posted?['mealServedPortions'], 0);
      expect(posted?['dishes'].single['servedPortions'], 0);
      expect(posted?['dishes'].single['dishCookedPortions'], 20);
    },
  );

  testWidgets('serving corrections send the current settlement snapshot', (
    tester,
  ) async {
    Map<String, Object?>? posted;
    final repository = SchoolRepositoryImpl(
      MockClient((request) async {
        expect(request.method, 'POST');
        expect(request.url.path, '/api/kitchen/servings/$servingId/versions');
        posted = jsonDecode(request.body) as Map<String, Object?>;
        return json({
          'id': servingId,
          'versionId': versionId,
          'version': 2,
        }, 201);
      }),
      'https://mealtrace.test/api',
      () => 'fixture-session',
    );
    final school = SchoolController(repository, ['KITCHEN_STAFF'], () async {});
    addTearDown(repository.dispose);
    addTearDown(school.dispose);

    await tester.pumpWidget(
      MaterialApp(
        home: ServingEditor(
          controller: school,
          title: 'A1 · Bữa trưa',
          date: '2026-12-02',
          settledCount: 22,
          current: SchoolRecord({
            'id': servingId,
            'version': 1,
            'cookedPortions': 20,
            'mealServedPortions': 20,
          }),
          currentSettlementId: 'current-settlement',
          currentSnapshotToken: 'b' * 64,
          dishes: const [
            ServingDishDraft('Trứng hấp', {
              'plannedRecipeVersionId': 'recipe',
              'actualRecipeVersionId': 'recipe',
              'servedPortions': 20,
            }),
          ],
        ),
      ),
    );

    await tester.scrollUntilVisible(
      find.text('Lý do điều chỉnh'),
      150,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.enterText(
      find.widgetWithText(TextField, 'Lý do điều chỉnh'),
      'Cập nhật sau điều chỉnh suất',
    );
    await tester.enterText(
      find.widgetWithText(TextField, 'Lý do chênh lệch'),
      'Nấu trước khi bổ sung',
    );
    await tester.ensureVisible(find.text('Lưu bản phục vụ'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Lưu bản phục vụ'));
    await tester.pumpAndSettle();

    expect(posted, containsPair('expectedVersion', 1));
    expect(posted, containsPair('cookedPortions', 20));
    expect(posted, containsPair('mealServedPortions', 20));
    expect(posted, containsPair('varianceReason', 'Nấu trước khi bổ sung'));
    expect(posted, isNot(contains('confirmClosePendingAmendments')));
    expect(posted, containsPair('reason', 'Cập nhật sau điều chỉnh suất'));
    expect(posted, containsPair('settlementId', 'current-settlement'));
    expect(posted, containsPair('snapshotToken', 'b' * 64));
  });
}
