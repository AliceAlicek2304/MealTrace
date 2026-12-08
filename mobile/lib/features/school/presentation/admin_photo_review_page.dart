import 'dart:typed_data';

import 'package:flutter/material.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/school_models.dart';
import 'kitchen_workflow_widgets.dart';
import 'school_controller.dart';

class AdminPhotoReviewPage extends StatefulWidget {
  const AdminPhotoReviewPage({super.key, required this.controller});

  final SchoolController controller;

  @override
  State<AdminPhotoReviewPage> createState() => _AdminPhotoReviewPageState();
}

class _AdminPhotoReviewPageState extends State<AdminPhotoReviewPage> {
  static const pageSize = 20;
  var page = 1;
  late Future<SchoolResult> request = load();

  Future<SchoolResult> load() => widget.controller.execute(
    SchoolOperation.adminPhotos,
    input: {'page': page, 'pageSize': pageSize},
  );

  Future<void> review(SchoolRecord photo) async {
    final changed = await openWorkflow<bool>(
      context,
      AdminPhotoReviewDetailPage(controller: widget.controller, photo: photo),
    );
    if (changed == true && mounted) {
      setState(() => request = load());
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Duyệt ảnh minh chứng'),
      actions: [
        IconButton(
          tooltip: 'Tải lại',
          onPressed: () => setState(() => request = load()),
          icon: const Icon(Icons.refresh),
        ),
      ],
    ),
    body: SafeArea(
      child: FutureBuilder<SchoolResult>(
        future: request,
        builder: (context, snapshot) => WorkflowResultView(
          snapshot: snapshot,
          onRetry: () => setState(() => request = load()),
          builder: (result) {
            final pageCount = (result.total + pageSize - 1) ~/ pageSize;
            return ListView(
              padding: const EdgeInsets.all(16),
              children: [
                MealSectionTitle(
                  'Ảnh chờ duyệt',
                  subtitle: '${result.total} ảnh',
                ),
                if (result.records.isEmpty)
                  const MealEmpty('Hiện không có ảnh chờ duyệt.'),
                for (final photo in result.records)
                  Card(
                    child: ListTile(
                      leading: const MealIcon(Icons.photo_outlined, size: 42),
                      title: Text(
                        '${mealName(photo.text('mealType'))} · ${shortDate(photo.text('mealDate'))}',
                        maxLines: 2,
                        overflow: TextOverflow.ellipsis,
                      ),
                      subtitle: Text(
                        '${photo.text('className')} · nhận ${schoolTimestamp(photo.text('receivedAt'))}',
                      ),
                      trailing: const Icon(Icons.chevron_right),
                      onTap: () => review(photo),
                    ),
                  ),
                if (pageCount > 1)
                  Padding(
                    padding: const EdgeInsets.only(top: 12),
                    child: Row(
                      mainAxisAlignment: MainAxisAlignment.spaceBetween,
                      children: [
                        OutlinedButton.icon(
                          onPressed: page > 1
                              ? () => setState(() {
                                  page--;
                                  request = load();
                                })
                              : null,
                          icon: const Icon(Icons.chevron_left),
                          label: const Text('Trước'),
                        ),
                        Text('$page / $pageCount'),
                        OutlinedButton.icon(
                          onPressed: page < pageCount
                              ? () => setState(() {
                                  page++;
                                  request = load();
                                })
                              : null,
                          icon: const Icon(Icons.chevron_right),
                          label: const Text('Sau'),
                        ),
                      ],
                    ),
                  ),
              ],
            );
          },
        ),
      ),
    ),
  );
}

typedef _PhotoReviewData = ({
  SchoolRecord detail,
  Uint8List? bytes,
  String? imageError,
});

class AdminPhotoReviewDetailPage extends StatefulWidget {
  const AdminPhotoReviewDetailPage({
    super.key,
    required this.controller,
    required this.photo,
  });

  final SchoolController controller;
  final SchoolRecord photo;

  @override
  State<AdminPhotoReviewDetailPage> createState() =>
      _AdminPhotoReviewDetailPageState();
}

class _AdminPhotoReviewDetailPageState
    extends State<AdminPhotoReviewDetailPage> {
  late Future<_PhotoReviewData> request = load();
  bool saving = false;

  Future<_PhotoReviewData> load() async {
    final detailRequest = widget.controller.execute(
      SchoolOperation.servingPhoto,
      context: {'id': widget.photo.text('id')},
    );
    final imageRequest = widget.controller.execute(
      SchoolOperation.adminPhotoContent,
      context: {'id': widget.photo.text('id')},
    );
    final detail = (await detailRequest).summary;
    Uint8List? bytes;
    String? imageError;
    try {
      bytes = (await imageRequest).bytes;
      if (bytes == null) imageError = 'Không đọc được dữ liệu ảnh.';
    } catch (error) {
      imageError = error is SchoolFailure
          ? error.message
          : 'Không tải được ảnh. Vui lòng thử lại.';
    }
    return (detail: detail, bytes: bytes, imageError: imageError);
  }

  Future<String?> rejectReason() async {
    final reason = TextEditingController();
    String? validation;
    final result = await showDialog<String>(
      context: context,
      builder: (dialog) => StatefulBuilder(
        builder: (context, setDialogState) => AlertDialog(
          title: const Text('Từ chối ảnh'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              TextField(
                controller: reason,
                maxLength: 500,
                maxLines: 3,
                decoration: InputDecoration(
                  labelText: 'Lý do',
                  errorText: validation,
                ),
              ),
            ],
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(dialog),
              child: const Text('Quay lại'),
            ),
            FilledButton(
              onPressed: () {
                final value = reason.text.trim();
                if (value.isEmpty) {
                  setDialogState(() => validation = 'Vui lòng nhập lý do.');
                  return;
                }
                Navigator.pop(dialog, value);
              },
              child: const Text('Từ chối ảnh'),
            ),
          ],
        ),
      ),
    );
    reason.dispose();
    return result;
  }

  Future<void> decide(String decision, int expectedVersion) async {
    String? reason;
    if (decision == 'approve') {
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (dialog) => AlertDialog(
          title: const Text('Duyệt ảnh này?'),
          content: const Text('Ảnh đã duyệt sẽ được hiển thị cho phụ huynh.'),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(dialog, false),
              child: const Text('Quay lại'),
            ),
            FilledButton(
              onPressed: () => Navigator.pop(dialog, true),
              child: const Text('Duyệt ảnh'),
            ),
          ],
        ),
      );
      if (confirmed != true) return;
    } else {
      reason = await rejectReason();
      if (reason == null) return;
    }

    setState(() => saving = true);
    try {
      final input = <String, Object?>{
        'decision': decision,
        'expectedVersion': expectedVersion,
      };
      if (reason != null) input['reason'] = reason;
      await widget.controller.execute(
        SchoolOperation.reviewServingPhoto,
        context: {'id': widget.photo.text('id')},
        input: input,
      );
      if (!mounted) return;
      workflowNotice(
        context,
        decision == 'approve' ? 'Đã duyệt ảnh.' : 'Đã từ chối ảnh.',
      );
      Navigator.pop(context, true);
    } catch (error) {
      if (mounted) workflowError(context, error);
    } finally {
      if (mounted) setState(() => saving = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Chi tiết ảnh'),
      actions: [
        IconButton(
          tooltip: 'Tải lại',
          onPressed: saving ? null : () => setState(() => request = load()),
          icon: const Icon(Icons.refresh),
        ),
      ],
    ),
    body: SafeArea(
      child: FutureBuilder<_PhotoReviewData>(
        future: request,
        builder: (context, snapshot) {
          if (snapshot.connectionState != ConnectionState.done) {
            return const Center(child: CircularProgressIndicator());
          }
          if (snapshot.hasError) {
            final error = snapshot.error;
            return Center(
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Text(
                    error is SchoolFailure
                        ? error.message
                        : 'Không tải được thông tin ảnh.',
                  ),
                  TextButton(
                    onPressed: () => setState(() => request = load()),
                    child: const Text('Thử lại'),
                  ),
                ],
              ),
            );
          }
          final data = snapshot.requireData;
          final state = data.detail.text('reviewState');
          return ListView(
            padding: const EdgeInsets.all(16),
            children: [
              MealSectionTitle(
                '${mealName(widget.photo.text('mealType'))} · ${shortDate(widget.photo.text('mealDate'))}',
                subtitle: 'Lớp ${widget.photo.text('className')}',
              ),
              if (data.bytes case final bytes?)
                ClipRRect(
                  borderRadius: BorderRadius.circular(16),
                  child: ConstrainedBox(
                    constraints: const BoxConstraints(maxHeight: 420),
                    child: ColoredBox(
                      color: Theme.of(
                        context,
                      ).colorScheme.surfaceContainerHighest,
                      child: Image.memory(
                        bytes,
                        fit: BoxFit.contain,
                        cacheWidth: 1440,
                        semanticLabel: 'Ảnh phục vụ đang chờ duyệt',
                        errorBuilder: (context, error, stack) =>
                            const MealEmpty('Định dạng ảnh không hợp lệ.'),
                      ),
                    ),
                  ),
                )
              else
                MealEmpty(data.imageError ?? 'Không tải được ảnh.'),
              const SizedBox(height: 16),
              MealSectionTitle('Thông tin ảnh'),
              ListTile(
                title: const Text('Trạng thái'),
                subtitle: Text(switch (state) {
                  'PENDING_REVIEW' => 'Chờ duyệt',
                  'APPROVED' => 'Đã duyệt',
                  'REJECTED' => 'Đã từ chối',
                  _ => 'Chưa rõ trạng thái',
                }),
              ),
              ListTile(
                title: const Text('Chụp lúc'),
                subtitle: Text(schoolTimestamp(data.detail.text('capturedAt'))),
              ),
              ListTile(
                title: const Text('Máy chủ nhận lúc'),
                subtitle: Text(schoolTimestamp(data.detail.text('receivedAt'))),
              ),
              if (data.detail.text('reviewReason').isNotEmpty)
                ListTile(
                  title: const Text('Lý do'),
                  subtitle: Text(data.detail.text('reviewReason')),
                ),
              if (state == 'PENDING_REVIEW' && data.bytes != null) ...[
                const SizedBox(height: 12),
                FilledButton.icon(
                  onPressed: saving
                      ? null
                      : () => decide(
                          'approve',
                          data.detail.number('reviewVersion'),
                        ),
                  icon: saving
                      ? const SizedBox.square(
                          dimension: 18,
                          child: CircularProgressIndicator(strokeWidth: 2),
                        )
                      : const Icon(Icons.check_circle_outline),
                  label: const Text('Duyệt ảnh'),
                ),
                OutlinedButton.icon(
                  onPressed: saving
                      ? null
                      : () => decide(
                          'reject',
                          data.detail.number('reviewVersion'),
                        ),
                  icon: const Icon(Icons.close),
                  label: const Text('Từ chối ảnh'),
                ),
              ],
              if (state == 'PENDING_REVIEW' && data.bytes == null)
                const Padding(
                  padding: EdgeInsets.only(top: 12),
                  child: Text('Cần tải được ảnh trước khi duyệt hoặc từ chối.'),
                ),
            ],
          );
        },
      ),
    ),
  );
}
