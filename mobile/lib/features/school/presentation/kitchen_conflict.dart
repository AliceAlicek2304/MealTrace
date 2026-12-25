import 'package:flutter/material.dart';

import '../domain/school_models.dart';
import 'kitchen_settlements_page.dart';
import 'school_controller.dart';

String? kitchenConflict(SchoolFailure failure) => switch (failure.code) {
  'STALE_PREPARATION' =>
    'Bản chế biến đã thay đổi trên thiết bị khác. Kiểm tra lại nguồn trước khi lưu.',
  'STALE_SETTLEMENT' || 'INVALID_SETTLEMENT_SNAPSHOT' =>
    'Bản chốt đã đổi. Đối chiếu lại số suất trước khi lưu.',
  'KITCHEN_ACK_REQUIRED' =>
    'Bếp cần tiếp nhận bản chốt mới. Tải lại để mở màn hình tiếp nhận.',
  'SERVING_CONFLICT' ||
  'SERVING_ALREADY_RECORDED' ||
  'ALREADY_SERVED' => 'Đã có bản phục vụ mới. Tải lại để xem hồ sơ.',
  _ => null,
};

Future<bool> confirmDiscard(
  BuildContext context, {
  bool reload = false,
}) async =>
    await showDialog<bool>(
      context: context,
      builder: (dialog) => AlertDialog(
        scrollable: true,
        title: const Text('Bỏ thay đổi chưa lưu?'),
        content: Text(
          reload
              ? 'Nếu tải thành công, dữ liệu mới sẽ thay thế nội dung bạn vừa nhập.'
              : 'Nội dung vừa nhập chưa được lưu lên máy chủ.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(dialog, false),
            child: const Text('Giữ thay đổi'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(dialog, true),
            child: Text(reload ? 'Bỏ thay đổi và tải lại' : 'Bỏ thay đổi'),
          ),
        ],
      ),
    ) ==
    true;

// Keep the editor mounted while the kitchen reviews a new settlement.
Future<SchoolRecord> reviewedDay(
  BuildContext context,
  SchoolController controller,
  String dayId,
) async {
  Future<SchoolRecord> read() async => (await controller.execute(
    SchoolOperation.kitchenDiff,
    context: {'id': dayId},
  )).summary;
  var day = await read();
  if (!day.flag('isAcknowledged') && context.mounted) {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => KitchenSettlementDetailPage(
          repository: controller.repository,
          roles: controller.roles,
          onUnauthorized: controller.onUnauthorized,
          day: day,
        ),
      ),
    );
    day = await read();
  }
  if (!day.flag('isAcknowledged') || day.text('snapshotToken').isEmpty) {
    throw const SchoolFailure(
      'Bếp chưa tiếp nhận bản chốt mới. Nội dung đang nhập vẫn được giữ.',
      code: 'KITCHEN_ACK_REQUIRED',
    );
  }
  return day;
}

class KitchenConflictBar extends StatelessWidget {
  const KitchenConflictBar(this.message, this.reload, {super.key});
  final String message;
  final VoidCallback? reload;
  @override
  Widget build(BuildContext context) => SafeArea(
    top: false,
    minimum: const EdgeInsets.all(12),
    child: Column(
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Semantics(
          liveRegion: true,
          child: Text(
            message,
            style: TextStyle(color: Theme.of(context).colorScheme.error),
          ),
        ),
        FilledButton(
          onPressed: reload,
          child: Text(reload == null ? 'Đang tải…' : 'Tải lại dữ liệu'),
        ),
      ],
    ),
  );
}
