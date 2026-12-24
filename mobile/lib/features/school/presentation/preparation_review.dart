import 'package:flutter/foundation.dart';

import '../domain/school_models.dart';
import 'school_controller.dart';

const reviewAgain = SchoolFailure(
  'Dữ liệu đã thay đổi hoặc chưa thể kiểm tra đủ phiếu. Hãy đối chiếu lại phạm vi chế biến.',
  status: 409,
);

/// Scope is fixed when the operator opens the confirmation, never inferred
/// from a later selection. Only the IDs of pending requests are retained.
class PreparationReview {
  PreparationReview(
    this.controller,
    this.dayId,
    this.classId,
    this.token, {
    this.initial,
  });
  final SchoolController controller;
  final String dayId;
  final String? classId;
  final String token;
  final SchoolRecord? initial;

  List<SchoolRecord> rooms(SchoolRecord data) =>
      data
          .records('classDiffs')
          .where((room) => classId == null || room.text('classId') == classId)
          .toList()
        ..sort((a, b) => a.text('classId').compareTo(b.text('classId')));

  bool matches(SchoolRecord before, SchoolRecord after) =>
      listEquals(_key(before), _key(after));

  List<Object?> _key(SchoolRecord data) => [
    data.text('mealDayId'),
    data.text('date'),
    data.text('snapshotToken'),
    data.flag('isAcknowledged'),
    data.flag('isPreparationLocked'),
    data['pendingAmendmentCount'],
    data.record('publishedMenu')?['version'],
    for (final room in rooms(data))
      (
        room.text('classId'),
        room.text('className'),
        room.number('currentVersion'),
        room.number('appliedCount'),
        room.flag('isPreparationLocked'),
        room.flag('hasServing'),
      ),
  ];

  Future<SchoolRecord> refresh() async {
    final fresh = (await controller.execute(
      SchoolOperation.kitchenDiff,
      context: {'id': dayId},
    )).summary;
    if (fresh.text('snapshotToken') != token ||
        !fresh.flag('isAcknowledged') ||
        rooms(fresh).isEmpty ||
        (initial != null && !matches(initial!, fresh))) {
      throw reviewAgain;
    }
    return fresh;
  }

  Future<List<String>> _pendingInClass(String id) async {
    final seen = <String>{};
    final pending = <String>[];
    int? total;
    for (var page = 1; ; page++) {
      final result = await controller.execute(
        SchoolOperation.amendments,
        context: {'dayId': dayId},
        input: {'classId': id, 'page': page},
      );
      final data = result.summary;
      total ??= data.number('total', -1);
      if (data.text('classId') != id ||
          data.number('page') != page ||
          data.number('total', -1) != total ||
          total < 0 ||
          data.number('pageSize') != 25 ||
          result.records.length != (total - seen.length).clamp(0, 25)) {
        throw reviewAgain;
      }
      for (final row in result.records) {
        final requestId = row.text('id');
        if (requestId.isEmpty ||
            !seen.add(requestId) ||
            row.text('status').isEmpty) {
          throw reviewAgain;
        }
        if (row.text('status') == 'PENDING') pending.add('$id/$requestId');
      }
      if (seen.length == total) return pending;
    }
  }

  Future<List<String>> pendingIds(SchoolRecord data, int count) async {
    final total = data.number('pendingAmendmentCount', -1);
    if (count < 1 || count > total || (classId == null && count != total)) {
      throw reviewAgain;
    }
    final scope = rooms(data);
    final ids = <String>[];
    for (var i = 0; i < scope.length; i += 3) {
      final batch = await Future.wait(
        scope
            .skip(i)
            .take(3)
            .map((room) => _pendingInClass(room.text('classId'))),
      );
      ids.addAll(batch.expand((rows) => rows));
    }
    if (ids.length != count) throw reviewAgain;
    return ids..sort();
  }
}
