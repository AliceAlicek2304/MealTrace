import 'dart:async';
import 'dart:math';

import 'package:crypto/crypto.dart';
import 'package:flutter/foundation.dart';
import 'package:uuid/uuid.dart';

import '../domain/school_models.dart';
import '../domain/serving_evidence.dart';
import 'school_controller.dart';

class PhotoSyncController extends ChangeNotifier {
  PhotoSyncController(this.store, this.school, this.active);

  final ServingDeviceStore store;
  final SchoolController school;
  final bool Function() active;
  List<EvidencePhoto> photos = const [];
  String? error;
  String? uploadingId;
  bool _running = false;
  bool _closed = false;
  bool _foreground = true;
  Timer? _timer;

  void start() {
    _timer ??= Timer.periodic(const Duration(seconds: 15), (_) => sync());
    unawaited(sync());
  }

  void setForeground(bool foreground) {
    _foreground = foreground;
    if (foreground) unawaited(sync());
  }

  void _changed() {
    if (!_closed) notifyListeners();
  }

  Future<void> add(
    EvidenceTarget target,
    Uint8List bytes,
    DateTime capturedAt, {
    Map<String, Object?>? sample,
  }) async {
    if (_closed || !active()) {
      throw const SchoolFailure('Phiên đã thay đổi. Vui lòng đăng nhập lại.');
    }
    if (!isRecordId(target.servingId) || !isRecordId(target.versionId)) {
      throw const SchoolFailure('Chưa có phiên bản phục vụ để gắn ảnh.');
    }
    final png =
        bytes.length >= 8 &&
        listEquals(bytes.sublist(0, 8), [137, 80, 78, 71, 13, 10, 26, 10]);
    final jpeg =
        bytes.length >= 3 &&
        bytes[0] == 255 &&
        bytes[1] == 216 &&
        bytes[2] == 255;
    if (bytes.length > servingPhotoMaxBytes || (!png && !jpeg)) {
      throw const SchoolFailure('Chọn ảnh JPEG hoặc PNG tối đa 10 MB.');
    }
    final current = await store.photos();
    // A crash between queueing and clearing the draft must not overwrite
    // an upload that is already in progress or has already completed.
    if (sample != null &&
        current.any((photo) => photo.id == sample['clientPhotoId'])) {
      photos = current;
      _changed();
      return;
    }
    if (current.where((photo) => photo.sync != PhotoSync.synced).length >= 40) {
      throw const SchoolFailure(
        'Đã có 40 ảnh chưa gửi. Đồng bộ hoặc xóa ảnh lỗi trước khi chụp thêm.',
      );
    }
    if (_closed || !active()) throw const SchoolFailure('Phiên đã thay đổi.');
    await store.addPhoto(
      EvidencePhoto(
        id: sample?['clientPhotoId'] as String? ?? const Uuid().v4(),
        sample: sample,
        servingId: target.servingId,
        versionId: target.versionId,
        capturedAt: capturedAt,
        sha256: sha256.convert(bytes).toString(),
        contentType: png ? 'image/png' : 'image/jpeg',
      ),
      bytes,
    );
    photos = await store.photos();
    _changed();
    unawaited(sync());
  }

  Future<void> sync({bool retryNow = false}) async {
    if (_closed || _running || !_foreground || !active()) return;
    _running = true;
    error = null;
    try {
      photos = await store.photos();
      _changed();
      for (final photo in photos) {
        if (_closed || !_foreground || !active()) break;
        if (photo.sync != PhotoSync.queued && photo.sync != PhotoSync.retry) {
          continue;
        }
        if (!retryNow && (photo.retryAt?.isAfter(DateTime.now()) ?? false)) {
          continue;
        }
        uploadingId = photo.id;
        _changed();
        final result = await _send(photo);
        await store.updatePhoto(result);
        photos = await store.photos();
        uploadingId = null;
        _changed();
        if (result.sync == PhotoSync.retry) break;
      }
    } catch (_) {
      error = 'Không thể đọc hoặc lưu hàng đợi ảnh trên thiết bị.';
    } finally {
      uploadingId = null;
      _running = false;
      _changed();
    }
  }

  Future<EvidencePhoto> _send(EvidencePhoto photo) async {
    try {
      final bytes = await store.bytes(photo.id);
      if (sha256.convert(bytes).toString() != photo.sha256) {
        return photo.updated(PhotoSync.failed);
      }
      if (_closed || !active()) return photo;
      final sample = photo.sample;
      final operation = sample == null
          ? SchoolOperation.uploadServingPhoto
          : sample['additional'] == true
          ? SchoolOperation.addSampleImage
          : SchoolOperation.createSample;
      final result = await school.execute(
        operation,
        context: {'id': sample?['clientSampleId'] ?? photo.servingId},
        input: {'metadata': photo.metadata, 'fileBytes': bytes},
      );
      final response = result.summary;
      if (sample != null) {
        if (response.text('id') != sample['clientSampleId'] ||
            response.text('photoId') != photo.id) {
          return _retry(photo);
        }
        return photo.updated(PhotoSync.synced, serverId: response.text('id'));
      }
      if (!isRecordId(response.text('id')) ||
          response.text('clientPhotoId') != photo.id ||
          response.text('servingVersionId') != photo.versionId ||
          response.text('syncState') != 'SYNCED') {
        return _retry(photo);
      }
      return photo.updated(
        PhotoSync.synced,
        serverId: response.text('id'),
        reviewState: response.text('reviewState'),
      );
    } on SchoolFailure catch (failure) {
      if (failure.status == 409) {
        return photo.updated(PhotoSync.conflict, reviewState: failure.code);
      }
      if (const {400, 403, 413, 415, 422}.contains(failure.status)) {
        return photo.updated(PhotoSync.failed);
      }
      // A missing route or photo migration can become available after rollout.
      return _retry(photo);
    }
  }

  EvidencePhoto _retry(EvidencePhoto photo) => photo.updated(
    PhotoSync.retry,
    attempts: photo.attempts + 1,
    retryAt: DateTime.now().add(
      Duration(seconds: 15 * (1 << min(photo.attempts, 5))),
    ),
  );

  Future<void> refreshReview(EvidencePhoto photo) async {
    if (photo.serverId == null) return;
    final result = await school.execute(
      SchoolOperation.servingPhoto,
      context: {'id': photo.serverId},
    );
    if (_closed || !active()) return;
    await store.updatePhoto(
      photo.updated(
        PhotoSync.synced,
        reviewState: result.summary.text('reviewState'),
      ),
    );
    photos = await store.photos();
    _changed();
  }

  Future<void> remove(EvidencePhoto photo) async {
    if (_closed ||
        !active() ||
        (photo.sync != PhotoSync.failed && photo.sync != PhotoSync.conflict)) {
      return;
    }
    await store.removePhoto(photo);
    photos = await store.photos();
    _changed();
  }

  @override
  void dispose() {
    _closed = true;
    _timer?.cancel();
    super.dispose();
  }
}
