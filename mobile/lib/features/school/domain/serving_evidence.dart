import 'dart:typed_data';

enum PhotoSync { queued, retry, synced, conflict, failed }

class EvidencePhoto {
  const EvidencePhoto({
    required this.id,
    required this.servingId,
    required this.versionId,
    required this.capturedAt,
    required this.sha256,
    required this.contentType,
    this.sync = PhotoSync.queued,
    this.attempts = 0,
    this.retryAt,
    this.serverId,
    this.reviewState,
    this.sample,
  });

  final String id;
  final String servingId;
  final String versionId;
  final DateTime capturedAt;
  final String sha256;
  final String contentType;
  final PhotoSync sync;
  final int attempts;
  final DateTime? retryAt;
  final String? serverId;
  final String? reviewState;
  final Map<String, Object?>? sample;

  Map<String, Object?> get metadata => {
    ...?sample,
    'clientPhotoId': id,
    'servingVersionId': versionId,
    'capturedAt': capturedAt.toUtc().toIso8601String(),
    'sha256': sha256,
    'contentType': contentType,
  };

  EvidencePhoto updated(
    PhotoSync state, {
    int? attempts,
    DateTime? retryAt,
    String? serverId,
    String? reviewState,
  }) => EvidencePhoto(
    id: id,
    servingId: servingId,
    versionId: versionId,
    capturedAt: capturedAt,
    sha256: sha256,
    contentType: contentType,
    sync: state,
    attempts: attempts ?? this.attempts,
    retryAt: retryAt,
    serverId: serverId ?? this.serverId,
    reviewState: reviewState ?? this.reviewState,
    sample: sample,
  );
}

typedef ServingReference = ({
  String id,
  String mealDayId,
  String classId,
  String label,
  String versionId,
  int version,
});

typedef EvidenceTarget = ({String servingId, String versionId});

abstract interface class ServingDeviceStore {
  Future<void> saveSampleData(String key, Map<String, Object?>? value);
  Future<Map<String, dynamic>?> sampleData(String key);
  Future<void> saveSamplePreview(Uint8List? bytes);
  Future<Uint8List?> samplePreview();
  Future<List<EvidencePhoto>> photos();
  Future<void> addPhoto(EvidencePhoto photo, Uint8List bytes);
  Future<Uint8List> bytes(String id);
  Future<void> updatePhoto(EvidencePhoto photo);
  Future<void> removePhoto(EvidencePhoto photo);
  Future<List<ServingReference>> servings();
  Future<void> rememberServing(ServingReference serving);
  Future<void> setCaptureTarget(EvidenceTarget? target);
  Future<EvidenceTarget?> captureTarget();
}

bool isRecordId(String value) => RegExp(
  r'^[a-fA-F0-9]{8}-[a-fA-F0-9]{4}-[a-fA-F0-9]{4}-[a-fA-F0-9]{4}-[a-fA-F0-9]{12}$',
).hasMatch(value);
