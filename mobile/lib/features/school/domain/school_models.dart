import 'dart:typed_data';

const servingPhotoMaxBytes = 10 * 1024 * 1024;
const monthlyReportMaxExportBytes = 16 * 1024 * 1024;

enum SchoolOperation {
  suppliers,
  supplierHistory,
  createSupplier,
  reviseSupplier,
  sourceReceipts,
  sourceHistory,
  createSourceReceipt,
  reviseSourceReceipt,
  recipeCatalog,
  recipeVersions,
  menus,
  menuDetail,
  menuHistory,
  createMenu,
  reviseMenu,
  submitMenu,
  reviewMenu,
  publishMenu,
  menuNutrition,
  parentMenus,
  cookingPreparation,
  savePreparation,
  cookingIngredients,
  createServing,
  servingLookup,
  servingDetail,
  correctServing,
  servingHistory,
  uploadServingPhoto,
  sampleDishes,
  samples,
  sampleDetail,
  sampleImage,
  createSample,
  addSampleImage,
  disposeSample,
  servingPhoto,
  servingPhotoContent,
  adminPhotos,
  adminPhotoContent,
  reviewServingPhoto,
  parentPhotos,
  parentPhotoContent,
  createEstimate,
  estimate,
  estimateCsv,
  auditLogs,
  auditDetail,
  auditEntity,
  auditExport,
  ingredients,
  createIngredient,
  ingredientVersion,
  createRecipe,
  recipeVersion,
  nutrition,
  reportLineage,
  monthlyReports,
  monthlyReportDraft,
  monthlyReportVersion,
  previewMonthlyReport,
  createMonthlyReport,
  reviseMonthlyReport,
  rejectMonthlyReport,
  approveMonthlyReport,
  recomputeMonthlyReport,
  monthlyReportView,
  monthlyReportTrace,
  monthlyReportCsv,
  monthlyReportPdf,
  grantMonthlyReportScope,
  revokeMonthlyReportScope,
  userDetail,
  sendTestNotification,
  kitchenMealDays,
  kitchenSettlements,
  kitchenDiff,
  kitchenHistory,
  acknowledgeKitchen,
  lockPreparation,
  studentImportHistory,
  studentImportBatch,
  previewStudentImport,
  confirmStudentImport,
  parentLinkClasses,
  reviewLinkClasses,
  bulkReviewParentLinks,
  revokeParentLink,
  parentLinks,
  createParentLink,
  cancelParentLink,
  reviewableParentLinks,
  reviewParentLink,
  users,
  scopes,
  createUser,
  updateUser,
  resetPassword,
  changePassword,
  classes,
  assignedClasses,
  classStudents,
  createClass,
  editClass,
  students,
  scopedStudents,
  createStudent,
  editStudent,
  enrollments,
  changeEnrollment,
  linkParent,
  notificationSettings,
  years,
  yearConfiguration,
  nextYear,
  saveYear,
  children,
  absences,
  reportAbsence,
  replaceAbsence,
  cancelAbsence,
  teacherAttendance,
  saveTeacherAttendance,
  workflowDays,
  createMealDay,
  portions,
  settle,
  decisions,
  exceptionHistory,
  recordException,
  amendments,
  requestAmendment,
  amendmentDetail,
  reviewAmendment,
  calendar,
  schedule,
  calendarDay,
  previewSessions,
  generateSessions,
  calendarHistory,
  meals,
  mealDetail,
}

/// Immutable structured business response. JSON decoding belongs to data.
class SchoolRecord {
  SchoolRecord(Map<String, Object?> fields)
    : fields = Map.unmodifiable(
        fields.map((key, value) => MapEntry(key, _freeze(value))),
      );
  final Map<String, Object?> fields;
  static Object? _freeze(Object? value) {
    if (value is Map<String, Object?>) return SchoolRecord(value);
    if (value is List) {
      return List<Object?>.unmodifiable(
        value.map((Object? item) => _freeze(item)),
      );
    }
    if (value == null ||
        value is String ||
        value is num ||
        value is bool ||
        value is SchoolRecord) {
      return value;
    }
    throw const FormatException('Invalid business data');
  }

  Object? operator [](String key) => fields[key];
  String text(String key) => fields[key]?.toString() ?? '';
  int number(String key, [int fallback = 0]) =>
      fields[key] is num ? (fields[key] as num).toInt() : fallback;
  bool flag(String key) => fields[key] == true;
  SchoolRecord? record(String key) =>
      fields[key] is SchoolRecord ? fields[key] as SchoolRecord : null;
  List<Object?> values(String key) =>
      fields[key] is List<Object?> ? fields[key] as List<Object?> : const [];
  List<SchoolRecord> records(String key) =>
      values(key).whereType<SchoolRecord>().toList(growable: false);
  String get title {
    for (final key in [
      'fullName',
      'studentName',
      'className',
      'name',
      'code',
      'date',
      'mealType',
    ]) {
      if (text(key).isNotEmpty) return text(key);
    }
    return 'Thông tin';
  }
}

class SchoolResult {
  SchoolResult({
    required this.summary,
    required List<SchoolRecord> records,
    this.bytes,
  }) : records = List.unmodifiable(records);
  final SchoolRecord summary;
  final List<SchoolRecord> records;
  final Uint8List? bytes;
  int get total => summary.number('total', records.length);
  int get pageSize => summary.number('pageSize', 25);
}

class SchoolFailure implements Exception {
  const SchoolFailure(
    this.message, {
    this.status,
    this.code,
    this.pendingCount,
  });
  final String message;
  final int? status;
  final String? code;
  final int? pendingCount;
}

abstract interface class SchoolRepository {
  Future<SchoolResult> execute(
    SchoolOperation operation, {
    Map<String, Object?> context = const {},
    Map<String, Object?> input = const {},
  });
  void dispose();
}

const adminRoles = ['ADMIN'];
const staffRoles = ['ADMIN', 'TEACHER'];
const portionRoles = ['ADMIN', 'TEACHER', 'KITCHEN_STAFF'];
const kitchenRoles = ['ADMIN', 'KITCHEN_STAFF'];

List<String> rolesFor(SchoolOperation op) => switch (op) {
  SchoolOperation.changePassword || SchoolOperation.years => const [],
  SchoolOperation.parentLinkClasses ||
  SchoolOperation.parentLinks ||
  SchoolOperation.createParentLink ||
  SchoolOperation.cancelParentLink ||
  SchoolOperation.children ||
  SchoolOperation.parentMenus ||
  SchoolOperation.parentPhotos ||
  SchoolOperation.parentPhotoContent => const ['PARENT'],
  SchoolOperation.adminPhotos ||
  SchoolOperation.adminPhotoContent ||
  SchoolOperation.reviewServingPhoto => adminRoles,
  SchoolOperation.absences ||
  SchoolOperation.reportAbsence ||
  SchoolOperation.replaceAbsence ||
  SchoolOperation.cancelAbsence => const ['PARENT'],
  SchoolOperation.assignedClasses ||
  SchoolOperation.workflowDays ||
  SchoolOperation.portions ||
  SchoolOperation.amendments ||
  SchoolOperation.amendmentDetail => portionRoles,
  SchoolOperation.teacherAttendance ||
  SchoolOperation.saveTeacherAttendance => const ['TEACHER'],
  SchoolOperation.reviewLinkClasses ||
  SchoolOperation.bulkReviewParentLinks ||
  SchoolOperation.revokeParentLink ||
  SchoolOperation.reviewableParentLinks ||
  SchoolOperation.reviewParentLink ||
  SchoolOperation.scopedStudents ||
  SchoolOperation.createStudent ||
  SchoolOperation.classStudents ||
  SchoolOperation.linkParent ||
  SchoolOperation.notificationSettings ||
  SchoolOperation.decisions ||
  SchoolOperation.exceptionHistory ||
  SchoolOperation.recordException ||
  SchoolOperation.requestAmendment => staffRoles,
  SchoolOperation.kitchenMealDays ||
  SchoolOperation.kitchenSettlements ||
  SchoolOperation.servingDetail ||
  SchoolOperation.cookingPreparation ||
  SchoolOperation.cookingIngredients ||
  SchoolOperation.servingLookup ||
  SchoolOperation.servingHistory ||
  SchoolOperation.servingPhoto ||
  SchoolOperation.samples ||
  SchoolOperation.sampleDishes ||
  SchoolOperation.sampleDetail ||
  SchoolOperation.sampleImage ||
  SchoolOperation.servingPhotoContent ||
  SchoolOperation.suppliers ||
  SchoolOperation.supplierHistory ||
  SchoolOperation.createSupplier ||
  SchoolOperation.reviseSupplier ||
  SchoolOperation.sourceReceipts ||
  SchoolOperation.sourceHistory ||
  SchoolOperation.createSourceReceipt ||
  SchoolOperation.reviseSourceReceipt ||
  SchoolOperation.recipeCatalog ||
  SchoolOperation.recipeVersions ||
  SchoolOperation.menus ||
  SchoolOperation.menuDetail ||
  SchoolOperation.menuHistory ||
  SchoolOperation.createMenu ||
  SchoolOperation.reviseMenu ||
  SchoolOperation.submitMenu ||
  SchoolOperation.menuNutrition ||
  SchoolOperation.createEstimate ||
  SchoolOperation.estimate ||
  SchoolOperation.estimateCsv ||
  SchoolOperation.ingredients ||
  SchoolOperation.createIngredient ||
  SchoolOperation.ingredientVersion ||
  SchoolOperation.createRecipe ||
  SchoolOperation.recipeVersion ||
  SchoolOperation.nutrition ||
  SchoolOperation.kitchenDiff ||
  SchoolOperation.kitchenHistory ||
  SchoolOperation.meals ||
  SchoolOperation.mealDetail => kitchenRoles,
  SchoolOperation.acknowledgeKitchen ||
  SchoolOperation.lockPreparation ||
  SchoolOperation.savePreparation ||
  SchoolOperation.createServing ||
  SchoolOperation.correctServing ||
  SchoolOperation.createSample ||
  SchoolOperation.addSampleImage ||
  SchoolOperation.disposeSample ||
  SchoolOperation.uploadServingPhoto => const ['KITCHEN_STAFF'],
  _ => adminRoles,
};

bool canExecute(
  SchoolOperation op,
  List<String> roles, {
  String? inspectorUntil,
}) =>
    !(rolesFor(op).length == 1 &&
        rolesFor(op).first == 'KITCHEN_STAFF' &&
        roles.contains('ADMIN')) &&
    (rolesFor(op).isEmpty ||
        rolesFor(op).any(roles.contains) ||
        (roles.isEmpty &&
            _inspectorReportReads.contains(op) &&
            inspectorUntil != null &&
            inspectorUntil.compareTo(schoolToday()) >= 0));

const _inspectorReportReads = {
  SchoolOperation.monthlyReportView,
  SchoolOperation.monthlyReportTrace,
  SchoolOperation.monthlyReportCsv,
  SchoolOperation.monthlyReportPdf,
};

String schoolToday() => DateTime.now()
    .toUtc()
    .add(const Duration(hours: 7))
    .toIso8601String()
    .substring(0, 10);

String schoolDateDisplay(String value) {
  if (!RegExp(r'^\d{4}-\d{2}-\d{2}$').hasMatch(value)) return value;
  return '${value.substring(8)}/${value.substring(5, 7)}/${value.substring(0, 4)}';
}
