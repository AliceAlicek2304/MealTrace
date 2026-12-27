import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';
import 'package:http/http.dart' as http;
import '../domain/school_models.dart';

class ApiRoute {
  const ApiRoute(this.method, this.path);
  final String method;
  final String path;
}

const schoolRoutes = <SchoolOperation, ApiRoute>{
  SchoolOperation.suppliers: ApiRoute('GET', '/kitchen/suppliers'),
  SchoolOperation.supplierHistory: ApiRoute(
    'GET',
    '/kitchen/suppliers/{id}/history',
  ),
  SchoolOperation.createSupplier: ApiRoute('POST', '/kitchen/suppliers'),
  SchoolOperation.reviseSupplier: ApiRoute(
    'POST',
    '/kitchen/suppliers/{id}/versions',
  ),
  SchoolOperation.sourceReceipts: ApiRoute(
    'GET',
    '/kitchen/ingredient-source-entries',
  ),
  SchoolOperation.sourceHistory: ApiRoute(
    'GET',
    '/kitchen/ingredient-source-entries/{id}/history',
  ),
  SchoolOperation.createSourceReceipt: ApiRoute(
    'POST',
    '/kitchen/ingredient-source-entries',
  ),
  SchoolOperation.reviseSourceReceipt: ApiRoute(
    'POST',
    '/kitchen/ingredient-source-entries/{id}/versions',
  ),
  SchoolOperation.recipeCatalog: ApiRoute('GET', '/kitchen/recipes'),
  SchoolOperation.recipeVersions: ApiRoute(
    'GET',
    '/kitchen/recipes/{id}/versions',
  ),
  SchoolOperation.menus: ApiRoute('GET', '/kitchen/menus'),
  SchoolOperation.menuDetail: ApiRoute('GET', '/kitchen/menus/{id}'),
  SchoolOperation.menuHistory: ApiRoute('GET', '/kitchen/menus/{id}/history'),
  SchoolOperation.createMenu: ApiRoute('POST', '/kitchen/menus'),
  SchoolOperation.reviseMenu: ApiRoute('POST', '/kitchen/menus/{id}/versions'),
  SchoolOperation.submitMenu: ApiRoute('POST', '/kitchen/menus/{id}/submit'),
  SchoolOperation.reviewMenu: ApiRoute('POST', '/admin/menus/{id}/review'),
  SchoolOperation.publishMenu: ApiRoute('POST', '/admin/menus/{id}/publish'),
  SchoolOperation.menuNutrition: ApiRoute(
    'GET',
    '/kitchen/menus/{id}/nutrition',
  ),
  SchoolOperation.parentMenus: ApiRoute(
    'GET',
    '/parent/students/{studentId}/menus',
  ),
  SchoolOperation.cookingPreparation: ApiRoute(
    'GET',
    '/kitchen/servings/preparation',
  ),
  SchoolOperation.savePreparation: ApiRoute(
    'POST',
    '/kitchen/servings/preparation',
  ),
  SchoolOperation.cookingIngredients: ApiRoute(
    'GET',
    '/kitchen/servings/preparation/ingredients',
  ),
  SchoolOperation.createServing: ApiRoute('POST', '/kitchen/servings'),
  SchoolOperation.sampleDishes: ApiRoute('GET', '/kitchen/food-samples/dishes'),
  SchoolOperation.samples: ApiRoute('GET', '/kitchen/food-samples'),
  SchoolOperation.sampleDetail: ApiRoute('GET', '/kitchen/food-samples/{id}'),
  SchoolOperation.sampleImage: ApiRoute(
    'GET',
    '/kitchen/food-samples/{id}/photos/{photoId}/content',
  ),
  SchoolOperation.createSample: ApiRoute('POST', '/kitchen/food-samples'),
  SchoolOperation.addSampleImage: ApiRoute(
    'POST',
    '/kitchen/food-samples/{id}/photos',
  ),
  SchoolOperation.disposeSample: ApiRoute(
    'POST',
    '/kitchen/food-samples/{id}/disposal',
  ),
  SchoolOperation.servingLookup: ApiRoute('GET', '/kitchen/servings/lookup'),
  SchoolOperation.servingDetail: ApiRoute('GET', '/kitchen/servings/{id}'),
  SchoolOperation.correctServing: ApiRoute(
    'POST',
    '/kitchen/servings/{id}/versions',
  ),
  SchoolOperation.servingHistory: ApiRoute(
    'GET',
    '/kitchen/servings/{id}/history',
  ),
  SchoolOperation.uploadServingPhoto: ApiRoute(
    'POST',
    '/kitchen/servings/{id}/photos',
  ),
  SchoolOperation.servingPhoto: ApiRoute('GET', '/kitchen/photos/{id}'),
  SchoolOperation.servingPhotoContent: ApiRoute(
    'GET',
    '/kitchen/photos/{id}/content',
  ),
  SchoolOperation.adminPhotos: ApiRoute('GET', '/admin/photos'),
  SchoolOperation.adminPhotoContent: ApiRoute(
    'GET',
    '/admin/photos/{id}/content',
  ),
  SchoolOperation.reviewServingPhoto: ApiRoute(
    'POST',
    '/admin/photos/{id}/review',
  ),
  SchoolOperation.parentPhotos: ApiRoute(
    'GET',
    '/parent/students/{studentId}/photos',
  ),
  SchoolOperation.parentPhotoContent: ApiRoute(
    'GET',
    '/parent/students/{studentId}/photos/{photoId}/content',
  ),
  SchoolOperation.createEstimate: ApiRoute(
    'POST',
    '/kitchen/ingredient-estimates',
  ),
  SchoolOperation.estimate: ApiRoute(
    'GET',
    '/kitchen/ingredient-estimates/{id}',
  ),
  SchoolOperation.estimateCsv: ApiRoute(
    'GET',
    '/kitchen/ingredient-estimates/{id}/export',
  ),
  SchoolOperation.auditLogs: ApiRoute('GET', '/admin/audit-logs'),
  SchoolOperation.auditDetail: ApiRoute('GET', '/admin/audit-logs/{id}'),
  SchoolOperation.auditEntity: ApiRoute(
    'GET',
    '/admin/audit-logs/entities/{entityType}/{entityId}',
  ),
  SchoolOperation.auditExport: ApiRoute('GET', '/admin/audit-logs/export'),
  SchoolOperation.ingredients: ApiRoute('GET', '/kitchen/ingredients'),
  SchoolOperation.createIngredient: ApiRoute('POST', '/kitchen/ingredients'),
  SchoolOperation.ingredientVersion: ApiRoute(
    'POST',
    '/kitchen/ingredients/{id}/ingredient-versions',
  ),
  SchoolOperation.createRecipe: ApiRoute('POST', '/kitchen/recipes'),
  SchoolOperation.recipeVersion: ApiRoute(
    'POST',
    '/kitchen/recipes/{id}/versions',
  ),
  SchoolOperation.nutrition: ApiRoute(
    'GET',
    '/kitchen/recipes/{id}/versions/{v}/nutrition',
  ),
  SchoolOperation.reportLineage: ApiRoute('GET', '/reports/{id}/lineage'),
  SchoolOperation.monthlyReports: ApiRoute('GET', '/admin/reports'),
  SchoolOperation.monthlyReportDraft: ApiRoute('GET', '/admin/reports/{id}'),
  SchoolOperation.monthlyReportVersion: ApiRoute(
    'GET',
    '/admin/reports/{id}/versions/{version}',
  ),
  SchoolOperation.previewMonthlyReport: ApiRoute(
    'POST',
    '/report-drafts/preview',
  ),
  SchoolOperation.createMonthlyReport: ApiRoute(
    'POST',
    '/admin/reports/drafts',
  ),
  SchoolOperation.reviseMonthlyReport: ApiRoute(
    'POST',
    '/admin/reports/{id}/revisions',
  ),
  SchoolOperation.rejectMonthlyReport: ApiRoute(
    'POST',
    '/admin/reports/{id}/reject',
  ),
  SchoolOperation.approveMonthlyReport: ApiRoute(
    'POST',
    '/admin/reports/{id}/approve',
  ),
  SchoolOperation.recomputeMonthlyReport: ApiRoute(
    'POST',
    '/admin/reports/{id}/recomputations',
  ),
  SchoolOperation.monthlyReportView: ApiRoute('GET', '/reports/{id}'),
  SchoolOperation.monthlyReportTrace: ApiRoute('GET', '/reports/{id}/trace'),
  SchoolOperation.monthlyReportCsv: ApiRoute('GET', '/reports/{id}/csv'),
  SchoolOperation.monthlyReportPdf: ApiRoute('GET', '/reports/{id}/pdf'),
  SchoolOperation.grantMonthlyReportScope: ApiRoute(
    'POST',
    '/admin/reports/{id}/inspector-scopes',
  ),
  SchoolOperation.revokeMonthlyReportScope: ApiRoute(
    'DELETE',
    '/admin/reports/{id}/inspector-scopes/{scopeId}',
  ),
  SchoolOperation.userDetail: ApiRoute('GET', '/admin/users/{id}'),
  SchoolOperation.sendTestNotification: ApiRoute(
    'POST',
    '/admin/notifications/test',
  ),
  SchoolOperation.kitchenMealDays: ApiRoute('GET', '/meal-days'),
  SchoolOperation.kitchenSettlements: ApiRoute(
    'GET',
    '/kitchen/settlements/search',
  ),
  SchoolOperation.kitchenDiff: ApiRoute(
    'GET',
    '/kitchen/settlements/{id}/diff',
  ),
  SchoolOperation.kitchenHistory: ApiRoute(
    'GET',
    '/kitchen/settlements/{id}/acknowledgements',
  ),
  SchoolOperation.acknowledgeKitchen: ApiRoute(
    'POST',
    '/kitchen/settlements/{id}/acknowledge',
  ),
  SchoolOperation.lockPreparation: ApiRoute(
    'POST',
    '/kitchen/settlements/{id}/preparation-lock',
  ),
  SchoolOperation.studentImportHistory: ApiRoute(
    'GET',
    '/admin/students/import/history',
  ),
  SchoolOperation.studentImportBatch: ApiRoute(
    'GET',
    '/admin/students/import/history/{id}',
  ),
  SchoolOperation.previewStudentImport: ApiRoute(
    'POST',
    '/admin/students/import/preview',
  ),
  SchoolOperation.confirmStudentImport: ApiRoute(
    'POST',
    '/admin/students/import/confirm',
  ),
  SchoolOperation.parentLinkClasses: ApiRoute(
    'GET',
    '/parent/link-requests/classes',
  ),
  SchoolOperation.reviewLinkClasses: ApiRoute(
    'GET',
    '/student-link-requests/classes',
  ),
  SchoolOperation.bulkReviewParentLinks: ApiRoute(
    'POST',
    '/student-link-requests/bulk-review',
  ),
  SchoolOperation.revokeParentLink: ApiRoute(
    'POST',
    '/student-link-requests/{id}/revoke',
  ),
  SchoolOperation.parentLinks: ApiRoute('GET', '/parent/link-requests'),
  SchoolOperation.createParentLink: ApiRoute('POST', '/parent/link-requests'),
  SchoolOperation.cancelParentLink: ApiRoute(
    'POST',
    '/parent/link-requests/{id}/cancel',
  ),
  SchoolOperation.reviewableParentLinks: ApiRoute(
    'GET',
    '/student-link-requests',
  ),
  SchoolOperation.reviewParentLink: ApiRoute(
    'POST',
    '/student-link-requests/{id}/review',
  ),
  SchoolOperation.users: ApiRoute('GET', '/admin/users'),
  SchoolOperation.scopes: ApiRoute('GET', '/admin/scope-options'),
  SchoolOperation.createUser: ApiRoute('POST', '/admin/users'),
  SchoolOperation.updateUser: ApiRoute('PUT', '/admin/users/{id}'),
  SchoolOperation.resetPassword: ApiRoute(
    'POST',
    '/admin/users/{id}/reset-password',
  ),
  SchoolOperation.changePassword: ApiRoute('POST', '/auth/change-password'),
  SchoolOperation.classes: ApiRoute('GET', '/admin/classes'),
  SchoolOperation.assignedClasses: ApiRoute('GET', '/classes'),
  SchoolOperation.classStudents: ApiRoute('GET', '/classes/{classId}/students'),
  SchoolOperation.createClass: ApiRoute('POST', '/classes'),
  SchoolOperation.editClass: ApiRoute('PUT', '/admin/classes/{id}'),
  SchoolOperation.students: ApiRoute('GET', '/admin/students'),
  SchoolOperation.scopedStudents: ApiRoute('GET', '/students/search'),
  SchoolOperation.createStudent: ApiRoute('POST', '/students'),
  SchoolOperation.editStudent: ApiRoute('PUT', '/admin/students/{id}'),
  SchoolOperation.enrollments: ApiRoute(
    'GET',
    '/admin/students/{id}/enrollments',
  ),
  SchoolOperation.changeEnrollment: ApiRoute(
    'POST',
    '/admin/students/{id}/enrollments',
  ),
  SchoolOperation.linkParent: ApiRoute(
    'POST',
    '/admin/students/{studentId}/parents',
  ),
  SchoolOperation.notificationSettings: ApiRoute(
    'GET',
    '/notifications/settings',
  ),
  SchoolOperation.years: ApiRoute('GET', '/academic-years'),
  SchoolOperation.yearConfiguration: ApiRoute('GET', '/admin/academic-years'),
  SchoolOperation.nextYear: ApiRoute(
    'GET',
    '/admin/academic-years/{code}/next',
  ),
  SchoolOperation.saveYear: ApiRoute('PUT', '/admin/academic-years/{code}'),
  SchoolOperation.children: ApiRoute('GET', '/parent/students'),
  SchoolOperation.absences: ApiRoute('GET', '/parent/absences/search'),
  SchoolOperation.reportAbsence: ApiRoute('POST', '/parent/absences'),
  SchoolOperation.replaceAbsence: ApiRoute(
    'POST',
    '/parent/absences/{id}/replace',
  ),
  SchoolOperation.cancelAbsence: ApiRoute(
    'POST',
    '/parent/absences/{id}/cancel',
  ),
  SchoolOperation.teacherAttendance: ApiRoute('GET', '/teacher/attendance'),
  SchoolOperation.saveTeacherAttendance: ApiRoute('PUT', '/teacher/attendance'),
  SchoolOperation.workflowDays: ApiRoute('GET', '/meal-days/workflow'),
  SchoolOperation.createMealDay: ApiRoute('POST', '/meal-days'),
  SchoolOperation.portions: ApiRoute('GET', '/meal-days/{dayId}/portions'),
  SchoolOperation.settle: ApiRoute('POST', '/meal-days/{dayId}/settle'),
  SchoolOperation.decisions: ApiRoute('GET', '/meal-days/{dayId}/decisions'),
  SchoolOperation.exceptionHistory: ApiRoute(
    'GET',
    '/meal-days/{dayId}/students/{studentId}/exceptions',
  ),
  SchoolOperation.recordException: ApiRoute(
    'POST',
    '/meal-days/{dayId}/exceptions',
  ),
  SchoolOperation.amendments: ApiRoute('GET', '/meal-days/{dayId}/amendments'),
  SchoolOperation.requestAmendment: ApiRoute(
    'POST',
    '/meal-days/{dayId}/amendments',
  ),
  SchoolOperation.amendmentDetail: ApiRoute(
    'GET',
    '/meal-days/{dayId}/amendments/{requestId}',
  ),
  SchoolOperation.reviewAmendment: ApiRoute(
    'POST',
    '/meal-days/{dayId}/amendments/{requestId}/review',
  ),
  SchoolOperation.calendar: ApiRoute('GET', '/admin/meal-calendar/{code}'),
  SchoolOperation.schedule: ApiRoute(
    'PUT',
    '/admin/meal-calendar/{code}/schedule',
  ),
  SchoolOperation.calendarDay: ApiRoute(
    'PUT',
    '/admin/meal-calendar/{code}/days/{date}',
  ),
  SchoolOperation.previewSessions: ApiRoute(
    'POST',
    '/admin/meal-calendar/{code}/preview',
  ),
  SchoolOperation.generateSessions: ApiRoute(
    'POST',
    '/admin/meal-calendar/{code}/generate',
  ),
  SchoolOperation.calendarHistory: ApiRoute(
    'GET',
    '/admin/meal-calendar/{code}/history',
  ),
  SchoolOperation.meals: ApiRoute('GET', '/meal-days/search'),
  SchoolOperation.mealDetail: ApiRoute('GET', '/meal-days/{dayId}'),
};

const arrayOperations = {
  SchoolOperation.cookingIngredients,
  SchoolOperation.sampleDishes,
  SchoolOperation.kitchenMealDays,
  SchoolOperation.servingHistory,
  SchoolOperation.kitchenHistory,
  SchoolOperation.parentLinkClasses,
  SchoolOperation.reviewLinkClasses,
  SchoolOperation.assignedClasses,
  SchoolOperation.classStudents,
  SchoolOperation.enrollments,
  SchoolOperation.years,
  SchoolOperation.yearConfiguration,
  SchoolOperation.children,
  SchoolOperation.calendarHistory,
};
const pagedOperations = {
  SchoolOperation.samples,
  SchoolOperation.adminPhotos,
  SchoolOperation.monthlyReports,
  SchoolOperation.suppliers,
  SchoolOperation.sourceReceipts,
  SchoolOperation.recipeCatalog,
  SchoolOperation.menus,
  SchoolOperation.ingredients,
  SchoolOperation.kitchenSettlements,
  SchoolOperation.studentImportHistory,
  SchoolOperation.parentLinks,
  SchoolOperation.reviewableParentLinks,
  SchoolOperation.users,
  SchoolOperation.classes,
  SchoolOperation.students,
  SchoolOperation.scopedStudents,
  SchoolOperation.absences,
  SchoolOperation.workflowDays,
  SchoolOperation.decisions,
  SchoolOperation.exceptionHistory,
  SchoolOperation.amendments,
  SchoolOperation.meals,
};

List<String> queryFields(SchoolOperation operation) => switch (operation) {
  SchoolOperation.adminPhotos => ['page', 'pageSize'],
  SchoolOperation.sampleDishes => ['servingVersionId'],
  SchoolOperation.samples => [
    'code',
    'servingVersionId',
    'page',
    'date',
    'dish',
    'classroom',
    'mealType',
    'disposed',
  ],
  SchoolOperation.monthlyReports => [
    'periodStart',
    'periodEnd',
    'classId',
    'state',
    'page',
    'pageSize',
  ],
  SchoolOperation.monthlyReportDraft => ['view'],
  SchoolOperation.monthlyReportView ||
  SchoolOperation.monthlyReportTrace ||
  SchoolOperation.monthlyReportCsv ||
  SchoolOperation.monthlyReportPdf => ['view', 'artifactId'],
  SchoolOperation.suppliers ||
  SchoolOperation.recipeCatalog => ['search', 'page', 'pageSize'],
  SchoolOperation.sourceReceipts => [
    'ingredientId',
    'from',
    'to',
    'page',
    'pageSize',
  ],
  SchoolOperation.menus => ['from', 'to', 'page', 'pageSize'],
  SchoolOperation.menuDetail => ['version'],
  SchoolOperation.menuNutrition => [
    'version',
    'mode',
    'ageGroup',
    'validAt',
    'knownAt',
  ],
  SchoolOperation.parentMenus || SchoolOperation.parentPhotos => ['from', 'to'],
  SchoolOperation.cookingIngredients => ['recipeVersionId'],
  SchoolOperation.cookingPreparation ||
  SchoolOperation.servingLookup => ['mealDayId', 'classId'],
  SchoolOperation.estimateCsv => ['format'],
  SchoolOperation.auditLogs ||
  SchoolOperation.auditEntity ||
  SchoolOperation.auditExport => [
    'from',
    'to',
    'actorId',
    'entityType',
    'entityId',
    'action',
    'page',
    'pageSize',
    'format',
  ],
  SchoolOperation.ingredients => ['search', 'page', 'pageSize'],
  SchoolOperation.nutrition => ['mode', 'validAt', 'knownAt'],
  SchoolOperation.parentLinks || SchoolOperation.reviewableParentLinks => [
    'status',
    'page',
    'pageSize',
    'classId',
    'schoolYear',
  ],
  SchoolOperation.users => ['page', 'pageSize', 'classId', 'search', 'role'],
  SchoolOperation.scopes => [
    'search',
    'classId',
    'classPage',
    'studentPage',
    'selectedClassIds',
    'selectedStudentIds',
  ],
  SchoolOperation.studentImportHistory => ['classId', 'page', 'pageSize'],
  SchoolOperation.classes => ['search', 'page', 'pageSize'],
  SchoolOperation.students || SchoolOperation.scopedStudents => [
    'classId',
    'search',
    'status',
    'parentStatus',
    'page',
    'pageSize',
  ],
  SchoolOperation.absences => [
    'studentId',
    'status',
    'search',
    'page',
    'pageSize',
  ],
  SchoolOperation.kitchenMealDays => ['from', 'to'],
  SchoolOperation.kitchenSettlements => ['date', 'page', 'pageSize'],
  SchoolOperation.workflowDays => ['date', 'page'],
  SchoolOperation.teacherAttendance => ['classId', 'date'],
  SchoolOperation.decisions => ['classId', 'search', 'page', 'pageSize'],
  SchoolOperation.exceptionHistory => ['page', 'pageSize'],
  SchoolOperation.amendments => ['classId', 'q', 'page', 'candidatePage'],
  SchoolOperation.calendar => ['from', 'to'],
  SchoolOperation.meals => ['date', 'status', 'search', 'page', 'pageSize'],
  _ => [],
};

class SchoolRepositoryImpl implements SchoolRepository {
  SchoolRepositoryImpl(this._client, this._baseUrl, this._token);
  final http.Client _client;
  final String _baseUrl;
  final String? Function() _token;
  bool _closed = false;
  @override
  Future<SchoolResult> execute(
    SchoolOperation operation, {
    Map<String, Object?> context = const {},
    Map<String, Object?> input = const {},
  }) async {
    if (_closed) throw const SchoolFailure('Yêu cầu đã kết thúc.');
    final token = _token();
    if (token == null) {
      throw const SchoolFailure('Vui lòng đăng nhập lại.', status: 401);
    }
    final route = schoolRoutes[operation]!;
    final path = route.path.replaceAllMapped(RegExp(r'\{(\w+)\}'), (match) {
      final value = context[match[1]] ?? input[match[1]];
      if (value == null || value.toString().isEmpty) {
        throw const SchoolFailure('Chưa chọn dữ liệu cần thao tác.');
      }
      return Uri.encodeComponent(value.toString());
    });
    final query = <String, String>{};
    if (route.method == 'GET') {
      for (final entry in {...context, ...input}.entries) {
        if (queryFields(operation).contains(entry.key) &&
            entry.value != null &&
            entry.value.toString().isNotEmpty) {
          query[entry.key] = entry.value.toString();
        }
      }
    }
    final uri = Uri.parse(
      '$_baseUrl$path',
    ).replace(queryParameters: query.isEmpty ? null : query);
    final uploading =
        operation == SchoolOperation.previewStudentImport ||
        operation == SchoolOperation.confirmStudentImport;
    final http.BaseRequest request;
    final photoUpload =
        operation == SchoolOperation.uploadServingPhoto ||
        operation == SchoolOperation.createSample ||
        operation == SchoolOperation.addSampleImage;
    if (photoUpload) {
      final bytes = input['fileBytes'];
      final metadata = input['metadata'];
      if (bytes is! List<int> ||
          bytes.isEmpty ||
          bytes.length > servingPhotoMaxBytes ||
          metadata is! Map) {
        throw const SchoolFailure('Ảnh minh chứng không hợp lệ.', status: 400);
      }
      request = http.MultipartRequest(route.method, uri)
        ..fields['metadata'] = jsonEncode(metadata)
        ..files.add(
          http.MultipartFile.fromBytes(
            'file',
            bytes,
            filename: metadata['contentType'] == 'image/png'
                ? 'photo.png'
                : 'photo.jpg',
          ),
        );
    } else if (uploading) {
      final bytes = input['fileBytes'];
      final filename = input['fileName']?.toString() ?? '';
      if (bytes is! List<int> ||
          bytes.isEmpty ||
          bytes.length > 5 * 1024 * 1024 ||
          !filename.toLowerCase().endsWith('.xlsx') ||
          input['classId'] is! String ||
          input['startDate'] is! String) {
        throw const SchoolFailure(
          'Chọn lớp, ngày bắt đầu và file XLSX tối đa 5 MB.',
        );
      }
      request = http.MultipartRequest(route.method, uri)
        ..fields.addAll({
          'classId': input['classId'] as String,
          'startDate': input['startDate'] as String,
        })
        ..files.add(
          http.MultipartFile.fromBytes('file', bytes, filename: filename),
        );
    } else {
      final regular = http.Request(route.method, uri);
      if (route.method != 'GET' && input.isNotEmpty) {
        regular.headers['Content-Type'] = 'application/json';
        regular.body = jsonEncode(input);
      }
      request = regular;
    }
    final imageRequest =
        operation == SchoolOperation.parentPhotoContent ||
        operation == SchoolOperation.sampleImage ||
        operation == SchoolOperation.adminPhotoContent ||
        operation == SchoolOperation.servingPhotoContent;
    final reportMime = switch (operation) {
      SchoolOperation.monthlyReportPdf => 'application/pdf',
      SchoolOperation.monthlyReportCsv => 'text/csv',
      _ => null,
    };
    if (imageRequest || reportMime != null || photoUpload) {
      request.followRedirects = false;
    }
    request.headers.addAll({
      'Authorization': 'Bearer $token',
      'Accept':
          reportMime ??
          (imageRequest ? 'image/jpeg, image/png' : 'application/json'),
    });
    try {
      final response = await _client
          .send(request)
          .then((response) {
            if (imageRequest) {
              return _readBoundedFile(response, {
                'image/jpeg',
                'image/png',
              }, servingPhotoMaxBytes);
            }
            if (reportMime != null) {
              return _readBoundedFile(response, {
                reportMime,
              }, monthlyReportMaxExportBytes);
            }
            return http.Response.fromStream(response);
          })
          .timeout(const Duration(seconds: 20));
      if (_closed || _token() != token) {
        throw const SchoolFailure(
          'Phiên đã thay đổi. Vui lòng tải lại.',
          // A late response must not invalidate a newer session.
        );
      }
      if (response.statusCode < 200 || response.statusCode >= 300) {
        if (response.statusCode == 409 || response.statusCode == 400) {
          final failure = _kitchenFailure(response);
          if (failure != null) throw failure;
        }
        throw SchoolFailure(switch (response.statusCode) {
          401 => 'Phiên đã hết hạn. Vui lòng đăng nhập lại.',
          403 => 'Bạn không có quyền thực hiện thao tác này.',
          404 => 'Không tìm thấy dữ liệu. Kiểm tra mã hoặc tải lại danh sách.',
          409
              when operation == SchoolOperation.reviseMonthlyReport &&
                  _errorCode(response.body) == 'UNCHANGED_INPUTS' =>
            'Dữ liệu nguồn chưa thay đổi. Chưa tạo bản mới.',
          409 =>
            'Dữ liệu vừa thay đổi hoặc đã tồn tại. Tải lại trước khi thao tác.',
          422 when operation == SchoolOperation.approveMonthlyReport =>
            switch (_errorCode(response.body)) {
              'REPORT_SOURCE_INCOMPLETE' =>
                'Báo cáo chưa đủ dữ liệu để phê duyệt. Kiểm tra các mục cảnh báo bên trên (chốt suất, bản ghi phục vụ thực tế hoặc phân bổ phiếu nguồn).',
              'REPORT_NUTRITION_INCOMPLETE' =>
                'Báo cáo thiếu dữ liệu dinh dưỡng. Kiểm tra phiên bản dinh dưỡng của nguyên liệu trong bản phục vụ trước khi phê duyệt.',
              _ =>
                'Báo cáo thiếu dữ liệu cần thiết. Kiểm tra các mục chưa đầy đủ.',
            },
          422 when operation == SchoolOperation.recomputeMonthlyReport => switch (_errorCode(
            response.body,
          )) {
            'HISTORICAL_INPUTS_INCOMPLETE' =>
              'Thiếu dữ liệu lịch sử tại thời điểm tính lại. Bổ sung dữ liệu còn thiếu rồi thử lại.',
            'HISTORICAL_NUTRIENT_PIN_MISSING' =>
              'Bản phục vụ chưa lưu phiên bản dinh dưỡng đã dùng. Kiểm tra dữ liệu phiên bản của nguyên liệu trong bản phục vụ.',
            'HISTORICAL_NUTRIENT_UNAVAILABLE' =>
              'Ít nhất một nguyên liệu không có phiên bản dinh dưỡng áp dụng tại ngày bữa ăn và đã được ghi nhận trước mốc “Dữ liệu biết đến”. Kiểm tra lịch sử phiên bản, ngày hiệu lực và thời điểm ghi nhận.',
            'HISTORICAL_SOURCE_UNAVAILABLE' =>
              'Không tìm thấy phiên bản phiếu nguồn cần thiết tại mốc dữ liệu đã chọn. Kiểm tra lịch sử phiếu nguồn.',
            'HISTORICAL_SOURCE_NOT_VALID_AT' =>
              'Phiếu nguồn chưa có hiệu lực vào ngày bữa ăn. Kiểm tra ngày tham chiếu của phiếu nguồn.',
            'HISTORICAL_SOURCE_LINEAGE_UNAVAILABLE' =>
              'Thiếu mắt xích lịch sử của phiếu nguồn. Kiểm tra các phiên bản trước và sau của phiếu.',
            'HISTORICAL_SUPPLIER_UNAVAILABLE' =>
              'Không tìm thấy phiên bản nhà cung cấp liên quan tại mốc dữ liệu đã chọn. Kiểm tra lịch sử nhà cung cấp.',
            'HISTORICAL_SUPPLIER_LINEAGE_UNAVAILABLE' =>
              'Thiếu mắt xích lịch sử của nhà cung cấp. Kiểm tra các phiên bản trước và sau của nhà cung cấp.',
            'HISTORICAL_MEAL_SCOPE_UNAVAILABLE' =>
              'Không xác định được phạm vi bữa ăn tại thời điểm đã chọn. Kiểm tra lại ngày hiệu lực và dữ liệu lịch sử.',
            'HISTORICAL_SETTLEMENT_STALE' =>
              'Bản chốt suất đã thay đổi so với báo cáo đã duyệt. Tải lại báo cáo để đối chiếu trước khi tính lại.',
            _ => _businessError(response.body),
          },
          400 || 422 => _businessError(response.body),
          413 => 'Ảnh vượt quá 10 MB.',
          429 => 'Thao tác quá nhanh. Vui lòng chờ và thử lại.',
          500
              when (operation == SchoolOperation.adminPhotoContent ||
                      operation == SchoolOperation.servingPhotoContent) &&
                  _errorCode(response.body) == 'PHOTO_STORAGE_MISSING' =>
            'Không tìm thấy file ảnh trên máy chủ đang kết nối. Cần dùng chung kho ảnh với máy đã gửi ảnh.',
          _ => 'Máy chủ chưa xử lý được yêu cầu. Vui lòng thử lại.',
        }, status: response.statusCode);
      }
      if (imageRequest || reportMime != null) {
        return SchoolResult(
          summary: SchoolRecord({}),
          records: [],
          bytes: response.bodyBytes,
        );
      }
      if (response.statusCode == 204 || response.body.isEmpty) {
        if (route.method == 'GET') {
          throw const FormatException();
        }
        return SchoolResult(summary: SchoolRecord({}), records: []);
      }
      if (operation == SchoolOperation.auditExport ||
          operation == SchoolOperation.estimateCsv) {
        return SchoolResult(
          summary: SchoolRecord({'csv': utf8.decode(response.bodyBytes)}),
          records: [],
        );
      }
      final Object? data = jsonDecode(utf8.decode(response.bodyBytes));
      if (arrayOperations.contains(operation) && data is! List ||
          !arrayOperations.contains(operation) && data is List) {
        throw const FormatException();
      }
      if (data is List) {
        return SchoolResult(
          summary: SchoolRecord({}),
          records: data.map(_record).toList(),
        );
      }
      var summary = _record(data);
      if (operation == SchoolOperation.reportLineage) {
        final rawSource = summary.text('sourceJson');
        Object? source;
        if (rawSource.length <= 100000) {
          try {
            source = jsonDecode(rawSource);
          } on FormatException {
            /* Keep report metadata readable. */
          }
        }
        summary = SchoolRecord({
          ...summary.fields,
          'source': source,
          'sourceUnavailable': source == null,
        });
      }
      if (pagedOperations.contains(operation) &&
          (summary['items'] is! List<Object?> ||
              summary['total'] is! int ||
              summary.number('total') < 0)) {
        throw const FormatException();
      }
      if (operation == SchoolOperation.portions &&
              summary['classes'] is! List<Object?> ||
          operation == SchoolOperation.teacherAttendance &&
              summary['students'] is! List<Object?> ||
          operation == SchoolOperation.calendar &&
              summary['days'] is! List<Object?>) {
        throw const FormatException();
      }
      final records = switch (operation) {
        SchoolOperation.previewStudentImport => summary.records('rows'),
        SchoolOperation.portions => summary.records('classes'),
        SchoolOperation.teacherAttendance => summary.records('students'),
        SchoolOperation.calendar => summary.records('days'),
        _ => summary.records('items'),
      };
      return SchoolResult(summary: summary, records: records);
    } on TimeoutException {
      throw const SchoolFailure(
        'Kết nối hết thời gian chờ. Tải lại để kiểm tra trước khi gửi lại.',
      );
    } on http.ClientException {
      throw const SchoolFailure(
        'Không kết nối được máy chủ. Kiểm tra mạng và thử lại.',
      );
    } on FormatException {
      throw const SchoolFailure('Dữ liệu phản hồi không hợp lệ.');
    } on TypeError {
      throw const SchoolFailure('Dữ liệu phản hồi không hợp lệ.');
    }
  }

  static Future<http.Response> _readBoundedFile(
    http.StreamedResponse response,
    Set<String> acceptedTypes,
    int limit,
  ) async {
    final successful = response.statusCode >= 200 && response.statusCode < 300;
    final contentType = response.headers['content-type']?.split(';').first;
    final maxBytes = successful ? limit : 16384;
    final bytes = BytesBuilder(copy: false);
    await for (final chunk in response.stream) {
      if (bytes.length + chunk.length > maxBytes) throw const FormatException();
      bytes.add(chunk);
    }
    if (successful && (bytes.isEmpty || !acceptedTypes.contains(contentType))) {
      throw const FormatException();
    }
    return http.Response.bytes(
      bytes.takeBytes(),
      response.statusCode,
      headers: response.headers,
    );
  }

  static SchoolRecord _record(Object? value) {
    if (value is! Map<String, dynamic>) throw const FormatException();
    return SchoolRecord(Map<String, Object?>.from(value));
  }

  static String? _errorCode(String body) {
    try {
      final decoded = jsonDecode(body);
      return decoded is Map && decoded['code'] is String
          ? decoded['code'] as String
          : null;
    } on FormatException {
      return null;
    }
  }

  static SchoolFailure? _kitchenFailure(http.Response response) {
    final code = _errorCode(response.body);
    final message = switch (code) {
      'PENDING_AMENDMENTS_CHANGED' || 'KITCHEN_SNAPSHOT_CONFLICT' =>
        'Dữ liệu đã thay đổi. Hãy đối chiếu lại và xác nhận lại.',
      'PENDING_AMENDMENTS_EXIST' => 'Còn yêu cầu điều chỉnh đang chờ duyệt.',
      'SAMPLE_CODE_EXISTS' => 'Mã mẫu đã được dùng. Hãy đổi nhãn và chụp lại.',
      'SAMPLE_CONFLICT' => 'Mẫu đã thay đổi. Tải lại để kiểm tra.',
      'SAMPLE_DISPOSED' => 'Mẫu đã được hủy.',
      'INVALID_SAMPLE' => 'Kiểm tra giờ lấy mẫu, lượng mẫu và vị trí bảo quản.',
      'ACK_DATE_MISMATCH' => 'Chỉ được tiếp nhận vào đúng ngày ăn.',
      'STALE_SETTLEMENT' || 'INVALID_SETTLEMENT_SNAPSHOT' =>
        'Bản chốt đã thay đổi. Tải lại và đối chiếu số suất mới.',
      'KITCHEN_ACK_REQUIRED' => 'Bếp cần tiếp nhận bản suất hiện hành trước.',
      'KITCHEN_PREPARATION_LOCKED' =>
        'Bếp đã khóa chế biến. Không thể điều chỉnh suất.',
      'STALE_PREPARATION' =>
        'Bản chế biến đã thay đổi. Mở lại lớp để lấy bản mới.',
      'ALREADY_SERVED' => 'Đã có hồ sơ phục vụ. Mở lại lớp để điều chỉnh.',
      'PREPARATION_LOCK_REQUIRED' =>
        'Cần khóa chế biến cho lớp hoặc cả bữa trước.',
      'INVALID_PREPARATION' =>
        'Kiểm tra nguyên liệu và phiếu nguồn cho từng món.',
      'PREPARATION_LOCK_CONFLICT' =>
        'Trạng thái chế biến vừa thay đổi. Tải lại để kiểm tra.',
      'REPORT_PERIOD_LOCKED' =>
        'Kỳ báo cáo đã duyệt. Không thể điều chỉnh suất.',
      'SERVING_ALREADY_RECORDED' ||
      'SERVING_CONFLICT' => 'Lớp đã ghi nhận phục vụ. Hãy mở lại hồ sơ.',
      'VARIANCE_REASON_REQUIRED' => 'Cần nhập lý do chênh lệch số suất.',
      'INVALID_PORTION_COUNTS' =>
        'Kiểm tra số suất nấu và số suất thực phục vụ.',
      _ => null,
    };
    if (message == null) return null;
    final pending =
        code == 'PENDING_AMENDMENTS_EXIST' ||
            code == 'PENDING_AMENDMENTS_CHANGED'
        ? jsonDecode(response.body)['pendingCount']
        : null;
    return SchoolFailure(
      message,
      status: response.statusCode,
      code: code,
      pendingCount: pending is int ? pending : null,
    );
  }

  static String _businessError(String body) {
    try {
      final Object? json = jsonDecode(body);
      if (json is Map<String, dynamic> &&
          json['code'] == 'NUTRIENT_DATA_MISSING') {
        final missing = json['missingIngredients'];
        final names = missing is List
            ? missing
                  .whereType<Map<String, dynamic>>()
                  .take(5)
                  .map((item) => item['name'])
                  .whereType<String>()
                  .map(
                    (name) =>
                        name.length > 80 ? '${name.substring(0, 80)}…' : name,
                  )
                  .join(', ')
            : '';
        return 'Chưa có dữ liệu dinh dưỡng phù hợp${names.isEmpty ? '.' : ': $names.'} Cập nhật nguyên liệu hoặc chọn lại thời điểm đối chiếu.';
      }
      if (json is Map<String, dynamic> && json['code'] == 'VALIDATION_ERROR') {
        return 'Thông tin chưa hợp lệ. Kiểm tra tên, định lượng, đơn vị và dữ liệu dinh dưỡng.';
      }
      if (json is Map<String, dynamic> &&
          (json['message'] is String || json['detail'] is String)) {
        final message = (json['message'] ?? json['detail']) as String;
        if (message.length <= 500) return message;
      }
    } catch (_) {
      /* No raw server response is shown. */
    }
    return 'Thông tin chưa hợp lệ. Kiểm tra các trường và thử lại.';
  }

  @override
  void dispose() {
    _closed = true;
    _client.close();
  }
}
