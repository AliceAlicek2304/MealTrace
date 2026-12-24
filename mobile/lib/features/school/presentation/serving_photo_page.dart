import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:image_picker/image_picker.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/school_models.dart';
import '../domain/serving_evidence.dart';
import 'kitchen_workflow_widgets.dart';
import 'photo_sync_controller.dart';
import 'food_samples_page.dart';

class ServingPhotoPage extends StatefulWidget {
  const ServingPhotoPage({super.key, required this.sync, this.serving});

  final PhotoSyncController sync;
  final ServingReference? serving;

  @override
  State<ServingPhotoPage> createState() => _ServingPhotoPageState();
}

class _ServingPhotoPageState extends State<ServingPhotoPage> {
  final picker = ImagePicker();
  final Map<String, Future<Uint8List>> _imageBytes = {};
  bool capturing = false;

  Future<Uint8List> _bytes(EvidencePhoto photo) => _imageBytes.putIfAbsent(
    photo.id,
    () async {
      if (photo.sync == PhotoSync.synced) {
        final serverId = photo.serverId;
        if (serverId == null) {
          throw const SchoolFailure('Ảnh đã gửi nhưng thiếu mã trên máy chủ.');
        }
        final result = await widget.sync.school.execute(
          SchoolOperation.servingPhotoContent,
          context: {'id': serverId},
        );
        return result.bytes ??
            (throw const SchoolFailure('Máy chủ không trả dữ liệu ảnh.'));
      }
      return widget.sync.store.bytes(photo.id);
    },
  );

  @override
  void initState() {
    super.initState();
    _recoverCapture();
  }

  Future<void> _add(
    EvidenceTarget target,
    XFile photo,
    DateTime capturedAt,
  ) async {
    if (await photo.length() > servingPhotoMaxBytes) {
      throw const SchoolFailure('Ảnh vượt quá 10 MB.');
    }
    await widget.sync.add(target, await photo.readAsBytes(), capturedAt);
    if (mounted) workflowNotice(context, 'Đã lưu ảnh vào hàng đợi.');
  }

  Future<void> _recoverCapture() async {
    try {
      final target = await widget.sync.store.captureTarget();
      if (target == null || !mounted) return;
      final recovered = await picker.retrieveLostData();
      if (!mounted) return;
      final file = recovered.files?.firstOrNull;
      if (file != null) {
        final refs = await widget.sync.store.servings();
        final match = refs
            .where(
              (item) =>
                  item.id == target.servingId &&
                  item.versionId == target.versionId,
            )
            .firstOrNull;
        if (match != null && mounted) {
          final keep = await showDialog<bool>(
            context: context,
            builder: (dialog) => AlertDialog(
              title: const Text('Khôi phục ảnh đã chụp?'),
              content: Text(match.label),
              actions: [
                TextButton(
                  onPressed: () => Navigator.pop(dialog, false),
                  child: const Text('Bỏ ảnh'),
                ),
                FilledButton(
                  onPressed: () => Navigator.pop(dialog, true),
                  child: const Text('Lưu ảnh'),
                ),
              ],
            ),
          );
          if (keep == true) await _add(target, file, await file.lastModified());
        }
      }
      await widget.sync.store.setCaptureTarget(null);
    } catch (error) {
      if (mounted) workflowError(context, error);
    }
  }

  Future<void> capture() async {
    final serving = widget.serving;
    if (capturing || serving == null || !widget.sync.active()) return;
    setState(() => capturing = true);
    final target = (servingId: serving.id, versionId: serving.versionId);
    try {
      if ((await widget.sync.store.sampleData('draft'))?['cameraPending'] ==
          true) {
        throw const SchoolFailure(
          'Mở nháp ở Mẫu thức ăn để khôi phục ảnh trước.',
        );
      }
      await widget.sync.store.setCaptureTarget(target);
      final photo = await picker.pickImage(
        source: ImageSource.camera,
        maxWidth: 2160,
        maxHeight: 2160,
        imageQuality: 88,
      );
      if (photo != null) await _add(target, photo, await photo.lastModified());
    } catch (error) {
      if (mounted) workflowError(context, error);
    } finally {
      try {
        await widget.sync.store.setCaptureTarget(null);
      } catch (error) {
        if (mounted) workflowError(context, error);
      }
      if (mounted) setState(() => capturing = false);
    }
  }

  Future<void> _photoAction(Future<void> Function() action) async {
    try {
      await action();
    } catch (error) {
      if (mounted) workflowError(context, error);
    }
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: widget.sync,
    builder: (context, _) {
      final serving = widget.serving;
      final photos = widget.sync.photos.reversed
          .where(
            (item) =>
                item.sample == null &&
                (serving == null || item.servingId == serving.id),
          )
          .toList();
      return DefaultTabController(
        length: 2,
        child: Scaffold(
          appBar: AppBar(
            title: const Text('Ảnh minh chứng'),
            bottom: const TabBar(
              tabs: [
                Tab(text: 'Ảnh bữa ăn'),
                Tab(text: 'Mẫu thức ăn'),
              ],
            ),
            actions: [
              IconButton(
                tooltip: 'Thử đồng bộ',
                onPressed: widget.sync.uploadingId != null
                    ? null
                    : () => widget.sync.sync(retryNow: true),
                icon: const Icon(Icons.sync),
              ),
            ],
          ),
          body: TabBarView(
            children: [
              SafeArea(
                child: ListView(
                  padding: const EdgeInsets.all(16),
                  children: [
                    if (serving != null) ...[
                      MealSectionTitle(
                        serving.label,
                        subtitle: 'Bản ${serving.version}',
                      ),
                      FilledButton.icon(
                        onPressed: capturing ? null : capture,
                        icon: const Icon(Icons.photo_camera_outlined),
                        label: const Text('Chụp ảnh'),
                      ),
                      const SizedBox(height: 12),
                    ],
                    if (widget.sync.error case final message?) Text(message),
                    if (photos.isEmpty)
                      const MealEmpty('Chưa có ảnh trên thiết bị này.'),
                    for (final photo in photos)
                      Card(
                        child: ListTile(
                          leading: photo.sync == PhotoSync.synced
                              ? const MealIcon(
                                  Icons.cloud_done_outlined,
                                  size: 56,
                                )
                              : FutureBuilder<Uint8List>(
                                  future: _bytes(photo),
                                  builder: (context, snapshot) => ClipRRect(
                                    borderRadius: BorderRadius.circular(10),
                                    child: SizedBox(
                                      width: 56,
                                      height: 56,
                                      child: snapshot.hasData
                                          ? Image.memory(
                                              snapshot.data!,
                                              fit: BoxFit.cover,
                                              cacheWidth: 240,
                                              errorBuilder:
                                                  (
                                                    context,
                                                    error,
                                                    stack,
                                                  ) => const Icon(
                                                    Icons.broken_image_outlined,
                                                  ),
                                            )
                                          : const ColoredBox(
                                              color: MealColors.lavender,
                                              child: Icon(Icons.photo_outlined),
                                            ),
                                    ),
                                  ),
                                ),
                          title: Text(
                            schoolTimestamp(photo.capturedAt.toIso8601String()),
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                          subtitle: Text(
                            widget.sync.uploadingId == photo.id
                                ? 'Đang gửi'
                                : syncLabel(photo),
                          ),
                          trailing: const Icon(Icons.chevron_right),
                          onTap: () => _details(photo),
                        ),
                      ),
                  ],
                ),
              ),
              FoodSamplesPage(sync: widget.sync, serving: serving),
            ],
          ),
        ),
      );
    },
  );

  String syncLabel(EvidencePhoto photo) => switch (photo.sync) {
    PhotoSync.queued => 'Chờ gửi',
    PhotoSync.retry => 'Sẽ tự gửi lại',
    PhotoSync.synced => 'Đã gửi · ${reviewLabel(photo.reviewState)}',
    PhotoSync.conflict => 'Ảnh bị xung đột',
    PhotoSync.failed => 'Gửi thất bại',
  };

  String reviewLabel(String? state) => switch (state) {
    'APPROVED' => 'Đã duyệt',
    'REJECTED' => 'Đã từ chối',
    'PENDING_REVIEW' => 'Chờ duyệt',
    _ => 'Chưa rõ trạng thái duyệt',
  };

  Future<void> _details(EvidencePhoto photo) async {
    final id = photo.serverId;
    await showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      builder: (sheet) => SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            mainAxisSize: MainAxisSize.min,
            children: [
              FutureBuilder<Uint8List>(
                future: _bytes(photo),
                builder: (context, snapshot) => ClipRRect(
                  borderRadius: BorderRadius.circular(16),
                  child: ConstrainedBox(
                    constraints: const BoxConstraints(maxHeight: 320),
                    child: snapshot.hasData
                        ? Image.memory(
                            snapshot.data!,
                            fit: BoxFit.contain,
                            cacheWidth: 1280,
                            errorBuilder: (context, error, stack) =>
                                const MealEmpty('Không đọc được ảnh.'),
                          )
                        : snapshot.hasError
                        ? Padding(
                            padding: const EdgeInsets.all(16),
                            child: Column(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                Text(
                                  snapshot.error is SchoolFailure
                                      ? (snapshot.error as SchoolFailure)
                                            .message
                                      : 'Không tải được ảnh. Vui lòng thử lại.',
                                  textAlign: TextAlign.center,
                                ),
                                TextButton(
                                  onPressed: () {
                                    if (mounted) {
                                      setState(
                                        () => _imageBytes.remove(photo.id),
                                      );
                                    }
                                  },
                                  child: const Text('Tải lại ảnh'),
                                ),
                              ],
                            ),
                          )
                        : const Padding(
                            padding: EdgeInsets.all(16),
                            child: MealEmpty('Đang tải ảnh…'),
                          ),
                  ),
                ),
              ),
              const SizedBox(height: 12),
              MealSectionTitle(
                syncLabel(photo),
                subtitle: schoolTimestamp(photo.capturedAt.toIso8601String()),
              ),
              if (id != null) ...[
                OutlinedButton.icon(
                  onPressed: () async {
                    await Clipboard.setData(ClipboardData(text: id));
                    if (sheet.mounted) Navigator.pop(sheet);
                    if (mounted) workflowNotice(context, 'Đã sao chép mã ảnh.');
                  },
                  icon: const Icon(Icons.copy),
                  label: const Text('Sao chép mã ảnh'),
                ),
                TextButton(
                  onPressed: () {
                    Navigator.pop(sheet);
                    _photoAction(() => widget.sync.refreshReview(photo));
                  },
                  child: const Text('Cập nhật trạng thái duyệt'),
                ),
              ],
              if (photo.sync == PhotoSync.failed ||
                  photo.sync == PhotoSync.conflict)
                TextButton(
                  onPressed: () {
                    Navigator.pop(sheet);
                    _photoAction(() => widget.sync.remove(photo));
                  },
                  child: const Text('Xóa ảnh lỗi khỏi thiết bị'),
                ),
            ],
          ),
        ),
      ),
    );
  }
}
