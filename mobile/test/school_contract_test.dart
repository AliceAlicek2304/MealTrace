import 'dart:io';
import 'package:flutter_test/flutter_test.dart';
import 'package:mealtrace_mobile/features/school/domain/school_models.dart';
import 'package:mealtrace_mobile/features/school/data/school_repository_impl.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_forms.dart';
import 'package:mealtrace_mobile/features/school/presentation/school_widgets.dart';
import 'support/school_fixtures.dart';

/// Checks the mobile commands against the authoritative BE request records.
/// This does not require a running API or send notifications to real people.
void main() {
  test('Android routes match BE, with only the documented workflow gaps', () {
    String normalized(String path) =>
        path.replaceAll(RegExp(r'\{[^}]+\}'), '{}');
    final covered = schoolRoutes.values
        .map((route) => '${route.method} ${normalized('/api${route.path}')}')
        .toSet();
    covered.addAll([
      'POST /api/auth/login',
      'POST /api/auth/register/otp',
      'POST /api/auth/register',
      'GET /api/auth/me', 'POST /api/auth/logout',
      // Search variants retain the same business UI and support the full dataset.
      'GET /api/parent/absences',
      'GET /api/meal-days',
      'GET /api/kitchen/settlements',
    ]);
    final features = Directory('../be/src/MealTrace.Api/Features');
    const deferred = {
      // Photo moderation is done in Web.
      'GET /api/admin/photos',
      'GET /api/admin/photos/{}/content',
      'POST /api/admin/photos/{}/review',
      'GET /api/kitchen/nutrition-references',
      'POST /api/admin/nutrition-references',
    };
    // WF-06 is integrated against the BE3 handoff in PR #23. Once its routes
    // land here, they participate in the same bidirectional coverage check.
    const monthlyReportHandoff = {
      'GET /api/admin/reports',
      'GET /api/admin/reports/{}',
      'GET /api/admin/reports/{}/versions/{}',
      'POST /api/report-drafts/preview',
      'POST /api/admin/reports/drafts',
      'POST /api/admin/reports/{}/revisions',
      'POST /api/admin/reports/{}/reject',
      'POST /api/admin/reports/{}/approve',
      'POST /api/admin/reports/{}/recomputations',
      'GET /api/reports/{}',
      'GET /api/reports/{}/trace',
      'GET /api/reports/{}/csv',
      'GET /api/reports/{}/pdf',
      'POST /api/admin/reports/{}/inspector-scopes',
      'DELETE /api/admin/reports/{}/inspector-scopes/{}',
    };
    final backend = <String>{};
    for (final file in features.listSync().whereType<File>()) {
      if (!file.path.endsWith('.cs')) continue;
      final source = file.readAsStringSync();
      final name = file.uri.pathSegments.last;
      final groups = <String, String>{
        'app': '',
        'kitchen': '/api/kitchen',
        'admin': '/api/admin',
        'parent': '/api/parent/students',
        if (name == 'AuditEndpoints.cs') 'group': '/api/admin/audit-logs',
      };
      final registrations = RegExp(
        r'var\s+(\w+)\s*=\s*(\w+)\.MapGroup\("([^"]*)"\)|(\w+)\.Map(Get|Post|Put|Delete|Patch)\(\s*"([^"]*)"',
      );
      for (final match in registrations.allMatches(source)) {
        if (match[1] != null) {
          final prefix = groups[match[2]];
          expect(prefix, isNotNull, reason: 'Unknown endpoint group in $name');
          groups[match[1]!] = '$prefix${match[3]}';
          continue;
        }
        final prefix = groups[match[4]];
        expect(prefix, isNotNull, reason: 'Unknown endpoint group in $name');
        backend.add(
          '${match[5]!.toUpperCase()} ${normalized('$prefix${match[6]}')}',
        );
      }
    }
    expect(backend.length, greaterThan(75));
    expect(covered, containsAll(monthlyReportHandoff));
    expect(
      covered.difference(backend).difference(monthlyReportHandoff),
      isEmpty,
      reason: 'Android routes absent in BE',
    );
    expect(
      backend.difference(covered),
      deferred,
      reason: 'APIs without Android coverage',
    );
  });
  const requests = {
    SchoolOperation.createUser: 'Accounts/AccountInput.cs',
    SchoolOperation.updateUser: 'Accounts/AccountInput.cs',
    SchoolOperation.resetPassword: 'Accounts/ResetPasswordInput.cs',
    SchoolOperation.changePassword: 'Auth/ChangePasswordRequest.cs',
    SchoolOperation.createClass: 'Workflow/CreateClass.cs',
    SchoolOperation.editClass: 'Students/EditClass.cs',
    SchoolOperation.createStudent: 'Workflow/CreateStudent.cs',
    SchoolOperation.editStudent: 'Students/EditStudent.cs',
    SchoolOperation.changeEnrollment: 'Students/ChangeEnrollment.cs',
    SchoolOperation.linkParent: 'Workflow/LinkParent.cs',
    SchoolOperation.saveYear: 'Workflow/YearDates.cs',
    SchoolOperation.reportAbsence: 'Workflow/ReportAbsence.cs',
    SchoolOperation.replaceAbsence: 'Workflow/ReportAbsence.cs',
    SchoolOperation.createMealDay: 'Workflow/CreateMealDay.cs',
    SchoolOperation.recordException: 'Meals/ExceptionInput.cs',
    SchoolOperation.requestAmendment: 'Portions/RequestInput.cs',
    SchoolOperation.reviewAmendment: 'Portions/ReviewInput.cs',
    SchoolOperation.schedule: 'Calendar/ScheduleInput.cs',
    SchoolOperation.calendarDay: 'Calendar/DayInput.cs',
    SchoolOperation.previewSessions: 'Calendar/GenerateInput.cs',
    SchoolOperation.generateSessions: 'Calendar/GenerateInput.cs',
  };
  for (final entry in requests.entries) {
    test('${entry.key} DTO keys remain compatible with BE contract', () {
      final source = File(
        '../be/src/MealTrace.Application/Dtos/${entry.value}',
      ).readAsStringSync();
      final properties =
          RegExp(r'(?:string|Guid|bool|int|DateOnly)(?:\[\])?\??\s+(\w+)')
              .allMatches(source)
              .map(
                (match) =>
                    '${match[1]![0].toLowerCase()}${match[1]!.substring(1)}',
              )
              .toSet();
      final input = formInput(
        schoolForms[entry.key]!,
        validSchoolValues(),
        validSchoolValues(),
      );
      expect(input.keys.where((key) => !properties.contains(key)), isEmpty);
      if (entry.key == SchoolOperation.createMealDay) {
        expect(
          schoolForms[entry.key]!.fields
              .singleWhere((field) => field.key == 'mealType')
              .initial,
          isNull,
          reason: 'Creating a session must require an explicit meal choice.',
        );
        expect(input['mealType'], 'Lunch');
        for (final mealType in ['Breakfast', 'Lunch', 'Snack']) {
          expect(
            formInput(schoolForms[entry.key]!, {
              ...validSchoolValues(),
              'mealType': mealType,
            }, validSchoolValues())['mealType'],
            mealType,
          );
        }
      }
      if (entry.key == SchoolOperation.schedule ||
          entry.key == SchoolOperation.calendarDay) {
        expect(input['mealTypes'], ['Lunch']);
        if (entry.key == SchoolOperation.schedule) {
          expect(
            schoolForms[entry.key]!.fields
                .singleWhere((field) => field.key == 'mealTypes')
                .initial,
            isNull,
            reason: 'A new weekly schedule must not select lunch implicitly.',
          );
        }
        final allMealTypes = ['Breakfast', 'Lunch', 'Snack'];
        expect(
          formInput(schoolForms[entry.key]!, {
            ...validSchoolValues(),
            'mealTypes': allMealTypes,
          }, validSchoolValues())['mealTypes'],
          allMealTypes,
        );
      }
      if (entry.key == SchoolOperation.reportAbsence) {
        expect(input, containsPair('fromDate', isA<String>()));
        expect(input, containsPair('toDate', isA<String>()));
        expect(input, isNot(contains('mealType')));
      }
      // Legacy optional inputs intentionally replaced by the web's newer flow.
      final omitted = switch (entry.key) {
        SchoolOperation.linkParent => {'email'},
        SchoolOperation.recordException => {'willEat'},
        SchoolOperation.requestAmendment => {'studentId'},
        SchoolOperation.previewSessions => {'previewToken'},
        _ => <String>{},
      };
      expect(input.keys.toSet(), properties.difference(omitted));
    });
  }
  test('Snack keeps the canonical API code and displays the agreed label', () {
    expect(displayValue('Snack'), 'Bữa phụ');
    expect(
      schoolForms[SchoolOperation.schedule]!.fields
          .singleWhere((field) => field.key == 'mealTypes')
          .options['Snack'],
      'Bữa phụ',
    );
  });
}
