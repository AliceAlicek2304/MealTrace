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
import 'package:mealtrace_mobile/features/school/presentation/cooking_page.dart';
import 'package:mealtrace_mobile/features/school/presentation/photo_sync_controller.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_controller.dart';
import 'package:mealtrace_mobile/features/school/presentation/serving_editor.dart';
import 'package:mealtrace_mobile/features/school/presentation/food_sample_form.dart';
import 'package:mealtrace_mobile/features/school/presentation/serving_photo_page.dart';

import 'support/school_fixtures.dart' show FakeSchoolRepository;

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
  for (final (swap, pending) in [
    (false, false),
    (true, false),
    (false, true),
  ]) {
    testWidgets(
      pending
          ? 'Serving confirms reviewed IDs, retains preparation, stops on changed list'
          : swap
          ? 'Replace recipe A with B, allocate 15 + 10 kg, justify 5 kg, reopen and serve'
          : 'Cook from template, reopen the saved sources, then serve without selecting again',
      (tester) async {
        tester.view.devicePixelRatio = 1;
        tester.view.physicalSize = const Size(360, 820);
        addTearDown(tester.view.resetDevicePixelRatio);
        addTearDown(tester.view.resetPhysicalSize);
        Map<String, dynamic>? snapshot;
        Map<String, dynamic>? served;
        final attempts = <Map<String, dynamic>>[];
        final repository = SchoolRepositoryImpl(
          MockClient((request) async {
            switch (request.url.path) {
              case '/api/kitchen/servings/preparation':
                if (request.method == 'GET') {
                  expect(request.url.queryParameters, {
                    'mealDayId': 'day',
                    'classId': 'class',
                  });
                  return snapshot == null ? json({}, 404) : json(snapshot!);
                }
                final payload =
                    jsonDecode(request.body) as Map<String, dynamic>;
                expect(payload['expectedRevision'], 0);
                final dish = payload['dishes'][0] as Map<String, dynamic>;
                expect(dish.containsKey('servedPortions'), isFalse);
                final line = dish['ingredients'][0];
                expect(dish['plannedRecipeVersionId'], 'recipe');
                expect(
                  dish['actualRecipeVersionId'],
                  swap ? 'other' : 'recipe',
                );
                expect(line['quantity'], swap ? 30000 : 1000);
                if (swap) {
                  expect(dish['substitutionReason'], 'Đổi thực đơn');
                  expect(line['allocations'], [
                    {
                      'sourceEntryVersionId': 'ref-A',
                      'quantity': 15000,
                      'unit': 'g',
                    },
                    {
                      'sourceEntryVersionId': 'ref-B',
                      'quantity': 10000,
                      'unit': 'g',
                    },
                  ]);
                  expect(line['sourceGap'], {
                    'missingQuantity': 5000,
                    'unit': 'g',
                    'reason': 'Đợi phiếu',
                  });
                }
                expect(line['nutrientVersionId'], 'nutrient');
                expect(line['allocations'][0]['sourceEntryVersionId'], 'ref-A');
                expect(line['allocations'][0]['sourceLabel'], isNull);
                snapshot = {
                  ...payload,
                  'revision': 1,
                  'recipeNames': {
                    'recipe': 'Trứng hấp',
                    'other': 'Trứng chiên',
                  },
                  'ingredientNames': {'egg': 'Trứng'},
                  'sourceLabels': {'ref-A': 'Trang trại A · Lô 25'},
                };
                return json({'revision': 1});
              case '/api/kitchen/recipes':
                return json({
                  'items': [
                    {'versionId': 'other', 'name': 'Trứng chiên', 'version': 2},
                  ],
                  'total': 1,
                  'pageSize': 20,
                });
              case '/api/kitchen/servings/preparation/ingredients':
                expect(
                  request.url.queryParameters['recipeVersionId'],
                  swap ? 'other' : 'recipe',
                );
                return json([
                  {
                    'ingredientId': 'egg',
                    'ingredientName': 'Trứng',
                    'quantityPerPortion': swap ? 1.5 : 50,
                    'weightBasis': 'gross',
                    'nutrientVersionId': 'nutrient',
                    'unit': swap ? 'kg' : 'g',
                  },
                ]);
              case '/api/kitchen/ingredient-source-entries':
                expect(request.url.queryParameters['ingredientId'], 'egg');
                return json({
                  'items': [
                    {
                      'versionId': 'ref-A',
                      'supplierName': 'Trang trại A',
                      'unit': 'g',
                      'quantity': swap ? 15000 : 1500,
                      'referenceDate': '2026-12-02',
                      'lotRef': 'Lô 25',
                    },
                    if (swap)
                      {
                        'versionId': 'ref-B',
                        'supplierName': 'Trang trại B',
                        'unit': 'g',
                        'quantity': 10000,
                        'referenceDate': '2026-12-02',
                        'lotRef': 'Lô 26',
                      },
                  ],
                  'total': swap ? 2 : 1,
                  'pageSize': 20,
                });
              case '/api/kitchen/settlements/day/diff':
                return json({
                  'snapshotToken': 'snapshot',
                  'isAcknowledged': true,
                  'pendingAmendmentCount': 1,
                  'classDiffs': [
                    {'classId': 'class'},
                  ],
                });
              case '/api/meal-days/day/amendments':
                expect(request.url.queryParameters['classId'], 'class');
                return json({
                  'classId': 'class',
                  'page': 1,
                  'pageSize': 25,
                  'total': 1,
                  'items': [
                    {'id': 'request-a', 'status': 'PENDING'},
                  ],
                });
              case '/api/kitchen/servings':
                final attempt =
                    jsonDecode(request.body) as Map<String, dynamic>;
                attempts.add(attempt);
                if (pending) {
                  return json({
                    'code': attempts.length == 1
                        ? 'PENDING_AMENDMENTS_EXIST'
                        : 'PENDING_AMENDMENTS_CHANGED',
                    'pendingCount': 1,
                  }, 409);
                }
                served = attempt;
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
        Future<void> open() async {
          await tester.pumpWidget(
            MaterialApp(
              home: CookingPage(
                key: UniqueKey(),
                controller: school,
                title: 'A1 · Bữa trưa',
                date: '2026-12-02',
                settledCount: 20,
                creation: const {
                  'mealDayId': 'day',
                  'classId': 'class',
                  'menuVersionId': 'menu',
                  'settlementId': 'settlement',
                  'snapshotToken': 'snapshot',
                },
                dishes: const [
                  ServingDishDraft('Trứng hấp', {
                    'plannedRecipeVersionId': 'recipe',
                    'actualRecipeVersionId': 'recipe',
                  }),
                ],
              ),
            ),
          );
          await tester.pumpAndSettle();
        }

        Future<void> tap(String label) async {
          final finder = find.text(label);
          if (finder.evaluate().isEmpty) {
            await tester.scrollUntilVisible(
              finder,
              150,
              scrollable: find.byType(Scrollable).first,
            );
          }
          await tester.ensureVisible(finder);
          await tester.pumpAndSettle();
          await tester.tap(finder);
          await tester.pumpAndSettle();
        }

        await open();
        await tap('Trứng hấp');
        expect(find.text('Số suất thực phục vụ'), findsNothing);
        if (swap) {
          await tap('Theo thực đơn');
          await tap('Trứng chiên');
          await tester.enterText(
            find.widgetWithText(TextField, 'Lý do đổi món'),
            'Đổi thực đơn',
          );
        }
        await tap('Chọn từ công thức');
        await tap('Trứng');
        await tap('Thêm phiếu nguồn');
        await tap('Trang trại A');
        await tester.enterText(
          find.widgetWithText(TextField, 'Phiếu 1 (g)'),
          swap ? '15000' : '1000',
        );
        if (swap) {
          await tap('Thêm phiếu nguồn');
          await tap('Trang trại B');
          await tester.enterText(
            find.widgetWithText(TextField, 'Phiếu 2 (g)'),
            '10000',
          );
          await tap('Lưu nguyên liệu');
          expect(find.textContaining('Nhập lý do cho phần'), findsOneWidget);
          await tester.enterText(
            find.widgetWithText(TextField, 'Lý do thiếu 5000.0 g'),
            'Đợi phiếu',
          );
        }
        await tap('Lưu nguyên liệu');
        await tap('Lưu món');
        await tester.binding.handlePopRoute();
        await tester.pumpAndSettle();
        await tap('Tiếp tục chỉnh');
        await tap('Lưu chế biến');
        expect(snapshot, isNotNull);
        expect(served, isNull);
        await open();
        await tap('Ghi nhận phục vụ');
        await tester.enterText(
          find.widgetWithText(TextField, 'Số suất đã nấu'),
          '20',
        );
        await tester.enterText(
          find.widgetWithText(TextField, 'Số suất phục vụ toàn bữa'),
          '20',
        );
        await tap(swap ? 'Trứng chiên' : 'Trứng hấp');
        expect(find.textContaining('Trang trại A · Lô 25'), findsOneWidget);
        expect(find.text('Thêm nguyên liệu'), findsNothing);
        await tester.enterText(
          find.widgetWithText(TextField, 'Số suất thực phục vụ'),
          '20',
        );
        await tap('Lưu món');
        await tap('Lưu bản phục vụ');
        expect(attempts.single['confirmClosePendingAmendments'], isFalse);
        expect(
          attempts.single.containsKey('expectedPendingAmendmentIds'),
          isFalse,
        );
        if (pending) {
          await tap('Đóng yêu cầu và lưu phục vụ');
          expect(attempts, hasLength(2));
          expect(attempts.last['preparationRevision'], 1);
          expect(attempts.last, {
            ...attempts.first,
            'confirmClosePendingAmendments': true,
            'expectedPendingAmendmentIds': ['request-a'],
          });
          expect(find.textContaining('Hãy đối chiếu lại'), findsOneWidget);
          expect(served, isNull);
          return;
        }
        expect(
          served?['dishes'][0]['actualRecipeVersionId'],
          swap ? 'other' : 'recipe',
        );
        expect(served?['preparationRevision'], 1);
        expect(served?['dishes'][0]['servedPortions'], 20);
        expect(served?['dishes'][0]['ingredients'], isEmpty);
      },
    );
  }
  test(
    'sample label switches date at Vietnamese midnight and is scoped to kitchen staff',
    () {
      expect(
        newSampleCode(DateTime.utc(2026, 12, 24, 17)),
        matches(RegExp(r'^MT-261225-[A-Z0-9]{8}$')),
      );
      for (final operation in [
        SchoolOperation.savePreparation,
        SchoolOperation.acknowledgeKitchen,
        SchoolOperation.lockPreparation,
        SchoolOperation.createServing,
        SchoolOperation.correctServing,
        SchoolOperation.uploadServingPhoto,
        SchoolOperation.createSample,
        SchoolOperation.addSampleImage,
        SchoolOperation.disposeSample,
      ]) {
        expect(canExecute(operation, ['KITCHEN_STAFF']), isTrue);
        expect(canExecute(operation, ['PARENT']), isFalse);
        expect(canExecute(operation, ['ADMIN']), isFalse);
        expect(canExecute(operation, ['ADMIN', 'KITCHEN_STAFF']), isFalse);
      }
    },
  );

  test(
    'sample upload retries the same label after restart without entering the meal photo endpoint',
    () async {
      final directory = await Directory.systemTemp.createTemp('sample-retry-');
      addTearDown(() => directory.delete(recursive: true));
      FileServingDeviceStore store(String scope) =>
          FileServingDeviceStore(scope, directory: Future.value(directory));
      final bytes = Uint8List.fromList([255, 216, 255, 217]);
      final draft = newSampleDraft(
        SchoolRecord({
          'servingId': servingId,
          'servingVersionId': versionId,
          'servedDishId': serverId,
          'dishName': 'Canh bí',
        }),
      );
      final disk = store('kitchen');
      await disk.saveSampleData('draft', draft);
      await disk.saveSamplePreview(bytes);
      expect(await store('other').sampleData('draft'), isNull);
      expect(await store('kitchen').samplePreview(), bytes);
      final sent = <String>[];
      final repo = SchoolRepositoryImpl(
        MockClient((request) async {
          expect(request.url.path, '/api/kitchen/food-samples');
          final line = utf8
              .decode(request.bodyBytes, allowMalformed: true)
              .split('\r\n')
              .firstWhere((s) => s.startsWith('{'));
          sent.add(line);
          if (sent.length == 1) throw http.ClientException('offline');
          return json({
            'id': draft['clientSampleId'],
            'photoId': draft['clientPhotoId'],
          });
        }),
        'https://mealtrace.test/api',
        () => 'session',
      );
      final school = SchoolController(repo, ['KITCHEN_STAFF'], () async {});
      addTearDown(repo.dispose);
      addTearDown(school.dispose);
      final before = PhotoSyncController(disk, school, () => true);
      before.setForeground(false);
      await before.add(
        (servingId: servingId, versionId: versionId),
        bytes,
        DateTime.now(),
        sample: {...draft, 'quantity': 100, 'location': 'Tủ 1'},
      );
      before.dispose();
      final first = PhotoSyncController(store('kitchen'), school, () => true);
      await first.sync();
      expect(first.photos.single.sync, PhotoSync.retry);
      first.dispose();
      final second = PhotoSyncController(store('kitchen'), school, () => true);
      addTearDown(second.dispose);
      await second.sync(retryNow: true);
      await Future.wait([
        second.sync(retryNow: true),
        second.sync(retryNow: true),
      ]);
      expect(await store('kitchen').photos(), hasLength(1));
      expect(sent, hasLength(2));
      expect(sent.first, sent.last);
      expect(second.photos.single.sample?['code'], draft['code']);
      expect(second.photos.single.sync, PhotoSync.synced);
      expect(await store('other').photos(), isEmpty);
      await expectLater(
        disk.bytes(second.photos.single.id),
        throwsA(isA<SchoolFailure>()),
      );
    },
  );

  testWidgets(
    'meal and sample tabs keep kitchen samples private and create a label before capture',
    (tester) async {
      final repo = FakeSchoolRepository();
      repo.handler = (op, context, input) async => SchoolResult(
        summary: SchoolRecord({}),
        records: op == SchoolOperation.sampleDishes
            ? [
                SchoolRecord({
                  'servingId': servingId,
                  'servingVersionId': versionId,
                  'servedDishId': serverId,
                  'dishName': 'Canh bí',
                }),
              ]
            : [],
      );
      final school = SchoolController(repo, ['KITCHEN_STAFF'], () async {});
      final sync = PhotoSyncController(_DraftStore(), school, () => true);
      addTearDown(school.dispose);
      addTearDown(sync.dispose);
      await tester.pumpWidget(
        MaterialApp(
          home: ServingPhotoPage(
            sync: sync,
            serving: (
              id: servingId,
              mealDayId: serverId,
              classId: photoId,
              label: 'A1',
              versionId: versionId,
              version: 1,
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text('Chụp ảnh'), findsOneWidget);
      await tester.tap(find.text('Mẫu thức ăn'));
      await tester.pumpAndSettle();
      expect(find.text('Canh bí'), findsOneWidget);
      await tester.tap(find.text('Tạo mẫu'));
      await tester.pumpAndSettle();
      expect(find.text('Chụp hộp mẫu'), findsOneWidget);
      expect(
        (await sync.store.sampleData('draft'))?['code'],
        startsWith('MT-'),
      );
      expect(tester.takeException(), isNull);
    },
  );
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

  for (final served in [19, 0, 21]) {
    testWidgets(
      '20 settled and cooked, $served served requires variance reason before one submission',
      (tester) async {
        final repo = FakeSchoolRepository();
        final school = SchoolController(repo, ['KITCHEN_STAFF'], () async {});
        addTearDown(school.dispose);
        await tester.pumpWidget(
          MaterialApp(
            home: ServingEditor(
              controller: school,
              title: 'A1',
              date: '2026-12-02',
              settledCount: 20,
              creation: const {
                'mealDayId': 'day',
                'classId': 'room',
                'preparationRevision': 1,
                'snapshotToken': 'token',
              },
              dishes: [
                ServingDishDraft('Canh', {
                  'plannedRecipeVersionId': 'A',
                  'actualRecipeVersionId': 'B',
                  'servedPortions': served,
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
          '$served',
        );
        final save = find.text('Lưu bản phục vụ');
        await tester.tap(save);
        await tester.pumpAndSettle();
        expect(find.textContaining('Nhập lý do chênh lệch'), findsOneWidget);
        expect(repo.calls, isEmpty);
        await tester.enterText(
          find.widgetWithText(TextField, 'Lý do chênh lệch'),
          '  Điều chỉnh tại lớp  ',
        );
        await tester.tap(save);
        await tester.pumpAndSettle();
        expect(repo.calls.single.operation, SchoolOperation.createServing);
        expect(repo.calls.single.input['varianceReason'], 'Điều chỉnh tại lớp');
        expect(repo.calls.single.input['mealServedPortions'], served);
        expect(repo.calls.single.input['cookedPortions'], 20);
      },
    );
  }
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

class _DraftStore implements ServingDeviceStore {
  final cache = <String, Map<String, dynamic>?>{};
  @override
  Future<Map<String, dynamic>?> sampleData(String key) async => cache[key];
  @override
  Future<void> saveSampleData(String key, Map<String, Object?>? data) async {
    cache[key] = data;
  }

  @override
  Future<Uint8List?> samplePreview() async => null;
  @override
  Future<void> saveSamplePreview(Uint8List? data) async {}
  @override
  Future<EvidenceTarget?> captureTarget() async => null;
  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
