import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:mealtrace_mobile/features/school/domain/school_models.dart';
import 'package:mealtrace_mobile/features/school/data/school_repository_impl.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_controller.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_forms.dart';
import 'support/school_fixtures.dart';

void main() {
  test(
    'Kitchen lock preserves pending conflict details for confirmation',
    () async {
      final repo = SchoolRepositoryImpl(
        MockClient((request) async {
          expect(request.method, 'POST');
          expect(
            request.url.path,
            '/api/kitchen/settlements/$schoolId/preparation-lock',
          );
          expect(jsonDecode(request.body), {
            'classId': otherId,
            'snapshotToken': 'b' * 64,
            'confirmClosePendingAmendments': false,
          });
          return http.Response(
            '{"code":"PENDING_AMENDMENTS_EXIST","pendingCount":2}',
            409,
            headers: {'content-type': 'application/problem+json'},
          );
        }),
        'https://example.test/api',
        () => 'session-test',
      );
      addTearDown(repo.dispose);
      await expectLater(
        repo.execute(
          SchoolOperation.lockPreparation,
          context: {'id': schoolId},
          input: {
            'classId': otherId,
            'snapshotToken': 'b' * 64,
            'confirmClosePendingAmendments': false,
          },
        ),
        throwsA(
          isA<SchoolFailure>()
              .having((e) => e.status, 'status', 409)
              .having((e) => e.code, 'code', 'PENDING_AMENDMENTS_EXIST')
              .having((e) => e.pendingCount, 'count', 2),
        ),
      );
    },
  );

  test(
    'Kitchen week sends both calendar bounds and parses pending meals',
    () async {
      final repo = SchoolRepositoryImpl(
        MockClient((request) async {
          expect(request.url.path, '/api/meal-days');
          expect(request.url.queryParameters, {
            'from': '2026-12-28',
            'to': '2027-01-03',
          });
          return http.Response(
            '[{"date":"2026-12-29","mealType":"Lunch","settledPortions":null}]',
            200,
          );
        }),
        'https://example.test/api',
        () => 'session-test',
      );
      addTearDown(repo.dispose);
      final result = await repo.execute(
        SchoolOperation.kitchenMealDays,
        input: {'from': '2026-12-28', 'to': '2027-01-03', 'page': 2},
      );
      expect(result.records.single.text('mealType'), 'Lunch');
      expect(result.records.single['settledPortions'], isNull);
    },
  );

  for (final operation in SchoolOperation.values) {
    test(
      '$operation sends authenticated requests with structured results',
      () async {
        http.Request? sent;
        final repo = SchoolRepositoryImpl(
          MockClient((request) async {
            sent = request;
            if ([
              SchoolOperation.parentPhotoContent,
              SchoolOperation.sampleImage,
              SchoolOperation.servingPhotoContent,
              SchoolOperation.adminPhotoContent,
            ].contains(operation)) {
              return http.Response.bytes(
                [255, 216, 255],
                200,
                headers: {'content-type': 'image/jpeg'},
              );
            }
            if (operation == SchoolOperation.monthlyReportCsv ||
                operation == SchoolOperation.monthlyReportPdf) {
              final mime = operation == SchoolOperation.monthlyReportPdf
                  ? 'application/pdf'
                  : 'text/csv';
              expect(request.headers['Accept'], mime);
              expect(request.followRedirects, isFalse);
              expect(request.url.queryParameters, {
                'view': 'recomputed',
                'artifactId': otherId,
              });
              return http.Response.bytes(
                [1, 2, 3],
                200,
                headers: {'content-type': '$mime; charset=utf-8'},
              );
            }
            return http.Response(
              jsonEncode(
                arrayOperations.contains(operation)
                    ? [
                        {'fullName': 'Nguyễn An'},
                      ]
                    : {
                        'items': [
                          {'fullName': 'Nguyễn An'},
                        ],
                        'total': 1,
                        'rows': [
                          {'row': 4, 'fullName': 'Nguyễn An', 'error': null},
                        ],
                        'canImport': true,
                        'classes': [
                          {'className': 'M1'},
                        ],
                        'days': [
                          {'date': schoolToday()},
                        ],
                        if (operation == SchoolOperation.teacherAttendance)
                          'students': [
                            {
                              'studentId': schoolId,
                              'fullName': 'Nguyễn An',
                              'status': 'UNMARKED',
                            },
                          ],
                      },
              ),
              200,
              headers: {'content-type': 'application/json; charset=utf-8'},
            );
          }),
          'https://example.test/api',
          () => 'session-test',
        );
        addTearDown(repo.dispose);
        final result = await repo.execute(
          operation,
          context: {
            ...validSchoolValues(),
            'version': 1,
            'scopeId': schoolId,
            if (operation == SchoolOperation.monthlyReportCsv ||
                operation == SchoolOperation.monthlyReportPdf) ...{
              'view': 'recomputed',
              'artifactId': otherId,
            },
            if (operation == SchoolOperation.parentPhotoContent ||
                operation == SchoolOperation.sampleImage)
              'photoId': schoolId,
          },
          input: switch (operation) {
            SchoolOperation.previewStudentImport ||
            SchoolOperation.confirmStudentImport => {
              'fileName': 'test.xlsx',
              'fileBytes': <int>[1, 2, 3],
              'classId': schoolId,
              'startDate': schoolToday(),
            },
            SchoolOperation.createSample ||
            SchoolOperation.addSampleImage ||
            SchoolOperation.uploadServingPhoto => {
              'fileBytes': <int>[255, 216, 255],
              'metadata': {'contentType': 'image/jpeg'},
            },
            _ => const {'search': 'Nguyễn & An', 'page': 2},
          },
        );
        expect(sent!.headers['Authorization'], 'Bearer session-test');
        expect(sent!.url.host, 'example.test');
        expect(sent!.url.path, startsWith('/api/'));
        expect(sent!.url.toString(), isNot(contains('{')));
        if ([
          SchoolOperation.parentPhotoContent,
          SchoolOperation.sampleImage,
          SchoolOperation.servingPhotoContent,
          SchoolOperation.adminPhotoContent,
        ].contains(operation)) {
          expect(result.bytes, [255, 216, 255]);
        } else if (operation == SchoolOperation.monthlyReportCsv ||
            operation == SchoolOperation.monthlyReportPdf) {
          expect(result.bytes, [1, 2, 3]);
        } else if (operation == SchoolOperation.auditExport ||
            operation == SchoolOperation.estimateCsv) {
          expect(result.summary.text('csv'), isNotEmpty);
        } else {
          expect(result.records.length, 1);
        }
        expect(sent!.url.queryParameters, isNot(contains('phoneNumber')));
        if (schoolRoutes[operation]!.method == 'GET') {
          expect(sent!.body, isEmpty);
        }
      },
    );
  }
  for (final status in [400, 401, 403, 409, 429, 500]) {
    test(
      'HTTP $status gives an actionable failure without retrying writes',
      () async {
        var count = 0;
        final repo = SchoolRepositoryImpl(
          MockClient((_) async {
            count++;
            return http.Response(
              '{"message":"Kiểm tra ngày hiệu lực"}',
              status,
              headers: {'content-type': 'application/json; charset=utf-8'},
            );
          }),
          'https://example.test/api',
          () => 'session-test',
        );
        addTearDown(repo.dispose);
        await expectLater(
          repo.execute(
            SchoolOperation.createClass,
            input: {'name': 'M1', 'schoolYear': '2026-2027'},
          ),
          throwsA(
            isA<SchoolFailure>().having((x) => x.status, 'status', status),
          ),
        );
        expect(count, 1);
      },
    );
  }
  const recomputeErrors = {
    'HISTORICAL_NUTRIENT_PIN_MISSING':
        'Bản phục vụ chưa lưu phiên bản dinh dưỡng đã dùng. Kiểm tra dữ liệu phiên bản của nguyên liệu trong bản phục vụ.',
    'HISTORICAL_NUTRIENT_UNAVAILABLE':
        'Ít nhất một nguyên liệu không có phiên bản dinh dưỡng áp dụng tại ngày bữa ăn và đã được ghi nhận trước mốc “Dữ liệu biết đến”. Kiểm tra lịch sử phiên bản, ngày hiệu lực và thời điểm ghi nhận.',
    'HISTORICAL_SOURCE_NOT_VALID_AT':
        'Phiếu nguồn chưa có hiệu lực vào ngày bữa ăn. Kiểm tra ngày tham chiếu của phiếu nguồn.',
    'HISTORICAL_INPUTS_INCOMPLETE':
        'Thiếu dữ liệu lịch sử tại thời điểm tính lại. Bổ sung dữ liệu còn thiếu rồi thử lại.',
    'HISTORICAL_MEAL_SCOPE_UNAVAILABLE':
        'Không xác định được phạm vi bữa ăn tại thời điểm đã chọn. Kiểm tra lại ngày hiệu lực và dữ liệu lịch sử.',
    'HISTORICAL_SETTLEMENT_STALE':
        'Bản chốt suất đã thay đổi so với báo cáo đã duyệt. Tải lại báo cáo để đối chiếu trước khi tính lại.',
  };
  for (final entry in recomputeErrors.entries) {
    test('Recompute explains ${entry.key}', () async {
      final repo = SchoolRepositoryImpl(
        MockClient(
          (_) async => http.Response(
            jsonEncode({'code': entry.key}),
            422,
            headers: {'content-type': 'application/json; charset=utf-8'},
          ),
        ),
        'https://example.test/api',
        () => 'session-test',
      );
      addTearDown(repo.dispose);
      await expectLater(
        repo.execute(
          SchoolOperation.recomputeMonthlyReport,
          context: {'id': schoolId},
        ),
        throwsA(
          isA<SchoolFailure>().having(
            (error) => error.message,
            'message',
            entry.value,
          ),
        ),
      );
    });
  }
  test(
    'Invalid JSON is rejected and sensitive response contents are not exposed',
    () async {
      final repo = SchoolRepositoryImpl(
        MockClient((_) async => http.Response('not-json private-token', 200)),
        'https://example.test/api',
        () => 'session-test',
      );
      addTearDown(repo.dispose);
      await expectLater(
        repo.execute(SchoolOperation.users),
        throwsA(
          isA<SchoolFailure>().having(
            (x) => x.message,
            'message',
            isNot(contains('private-token')),
          ),
        ),
      );
    },
  );
  test('Late business response cannot invalidate a newer session', () async {
    var token = 'first';
    final response = Completer<http.Response>();
    final repo = SchoolRepositoryImpl(
      MockClient((_) => response.future),
      'https://example.test/api',
      () => token,
    );
    addTearDown(repo.dispose);
    final pending = repo.execute(SchoolOperation.users);
    token = 'second';
    response.complete(http.Response('{"items":[]}', 200));
    await expectLater(
      pending,
      throwsA(isA<SchoolFailure>().having((x) => x.status, 'status', isNull)),
    );
  });
  test(
    'Changed filters ignore out-of-order results and clear stale records',
    () async {
      final repo = FakeSchoolRepository();
      final first = Completer<SchoolResult>(),
          second = Completer<SchoolResult>();
      repo.handler = (_, _, input) =>
          input['page'] == 1 ? first.future : second.future;
      final controller = SchoolController(repo, ['ADMIN'], () async {});
      addTearDown(controller.dispose);
      final old = controller.load(SchoolOperation.users, {}, {'page': 1});
      final recent = controller.load(SchoolOperation.users, {}, {'page': 2});
      second.complete(
        SchoolResult(summary: SchoolRecord({'total': 0}), records: []),
      );
      await recent;
      first.complete(schoolFixture(SchoolOperation.users));
      await old;
      expect(controller.result!.records, isEmpty);
    },
  );
  test('Role boundaries reject forbidden actions before any request', () async {
    final repo = FakeSchoolRepository();
    final controller = SchoolController(repo, ['PARENT'], () async {});
    addTearDown(controller.dispose);
    await expectLater(
      controller.execute(SchoolOperation.settle),
      throwsA(isA<SchoolFailure>()),
    );
    expect(repo.calls, isEmpty);
    await controller.execute(SchoolOperation.children);
    expect(repo.calls.single.operation, SchoolOperation.children);
  });
  test(
    'Unauthorized response clears session; forbidden response preserves it',
    () async {
      var invalidations = 0;
      final repo = FakeSchoolRepository();
      final controller = SchoolController(repo, ['ADMIN'], () async {
        invalidations++;
      });
      addTearDown(controller.dispose);
      for (final status in [403, 401]) {
        repo.handler = (_, _, _) async =>
            throw SchoolFailure('failure', status: status);
        await expectLater(
          controller.execute(SchoolOperation.users),
          throwsA(isA<SchoolFailure>()),
        );
      }
      expect(invalidations, 1);
    },
  );
  for (final form in schoolForms.values) {
    test(
      '${form.operation} builds only its DTO fields and preserves concurrency',
      () {
        final values = validSchoolValues();
        expect(validateForm(form, values, values), isNull);
        final input = formInput(form, values, values);
        expect(
          input.keys.toSet(),
          {
            ...form.bound,
            ...form.fields.map((field) => field.key),
            if (form.operation == SchoolOperation.editStudent) 'updateProfile',
          }.difference(
            form.operation == SchoolOperation.saveYear
                ? {'code'}
                : form.operation == SchoolOperation.createParentLink
                ? {'schoolYear'}
                : {},
          ),
        );
        if (form.bound.contains('expectedRevision')) {
          expect(input['expectedRevision'], 3);
        }
        if (form.bound.contains('baseSettlementId')) {
          expect(input['baseSettlementId'], schoolId);
        }
      },
    );
  }
  test(
    'Calendar generation preserves reviewed dates, version and preview token',
    () {
      final input = formInput(
        schoolForms[SchoolOperation.generateSessions]!,
        {},
        validSchoolValues(),
      );
      expect(input, {
        'from': schoolToday(),
        'to': schoolToday(),
        'expectedRevision': 3,
        'previewToken': 'preview-test',
      });
    },
  );
  test(
    'Account roles remove unrelated scope and calendar DTO uses numeric weekdays',
    () {
      final values = validSchoolValues()..['roles'] = <String>['ADMIN'];
      final input = formInput(
        schoolForms[SchoolOperation.createUser]!,
        values,
        {},
      );
      expect(input['classIds'], isEmpty);
      expect(input['studentIds'], isEmpty);
      expect(
        formInput(
          schoolForms[SchoolOperation.schedule]!,
          validSchoolValues(),
          validSchoolValues(),
        )['weekdays'],
        [1, 2, 3, 4, 5],
      );
    },
  );
  test(
    'Missing version, reversed dates, weak password and empty amendment fail validation',
    () {
      expect(
        validateForm(
          schoolForms[SchoolOperation.editStudent]!,
          validSchoolValues(),
          {},
        ),
        isNotNull,
      );
      expect(
        validateForm(schoolForms[SchoolOperation.reportAbsence]!, {
          ...validSchoolValues(),
          'toDate': '2000-01-01',
        }, {}),
        isNotNull,
      );
      expect(
        validateForm(schoolForms[SchoolOperation.changePassword]!, {
          ...validSchoolValues(),
          'newPassword': 'short',
        }, {}),
        isNotNull,
      );
      expect(
        validateForm(schoolForms[SchoolOperation.requestAmendment]!, {
          ...validSchoolValues(),
          'studentIds': <String>[],
          'quantity': null,
        }, validSchoolValues()),
        isNotNull,
      );
    },
  );
}
