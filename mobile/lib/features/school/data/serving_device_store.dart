import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:crypto/crypto.dart';
import 'package:path_provider/path_provider.dart';

import '../domain/school_models.dart';
import '../domain/serving_evidence.dart';

class FileServingDeviceStore implements ServingDeviceStore {
  FileServingDeviceStore(this.scope, {Future<Directory>? directory})
    : _root = directory ?? getApplicationSupportDirectory();

  final String scope;
  final Future<Directory> _root;

  Future<Directory> _directory() async {
    final key = sha256.convert(utf8.encode(scope));
    return Directory(
      '${(await _root).path}/serving/$key',
    ).create(recursive: true);
  }

  Future<File> _file(String name) async =>
      File('${(await _directory()).path}/$name');

  String _photoName(String id) {
    if (!isRecordId(id)) throw const FormatException();
    return 'photo-$id';
  }

  Future<void> _replace(File destination, List<int> bytes) async {
    final temp = File(
      '${destination.path}.${DateTime.now().microsecondsSinceEpoch}.tmp',
    );
    await temp.writeAsBytes(bytes, flush: true);
    await temp.rename(destination.path);
  }

  Future<void> _delete(File file) async {
    if (await file.exists()) await file.delete();
  }

  Future<File> _sampleFile(String key) {
    if (key != 'draft' && !isRecordId(key)) throw const FormatException();
    return _file('sample-$key.json');
  }

  @override
  Future<void> saveSampleData(String key, Map<String, Object?>? value) async {
    final file = await _sampleFile(key);
    if (value == null) {
      await _delete(file);
    } else {
      await _writeJson(file, value);
    }
  }

  @override
  Future<Map<String, dynamic>?> sampleData(String key) async {
    final file = await _sampleFile(key);
    if (!await file.exists()) return null;
    return _readJson(file);
  }

  @override
  Future<void> saveSamplePreview(Uint8List? bytes) async {
    final file = await _file('sample-preview.bin');
    if (bytes == null) {
      await _delete(file);
    } else {
      await _replace(file, bytes);
    }
  }

  @override
  Future<Uint8List?> samplePreview() async {
    final file = await _file('sample-preview.bin');
    if (!await file.exists()) return null;
    return file.readAsBytes();
  }

  Future<void> _writeJson(File file, Map<String, Object?> data) =>
      _replace(file, utf8.encode(jsonEncode(data)));

  Future<Map<String, dynamic>> _readJson(File file) async =>
      jsonDecode(await file.readAsString()) as Map<String, dynamic>;

  @override
  Future<List<EvidencePhoto>> photos() async {
    final photos = <EvidencePhoto>[];
    final directory = await _directory();
    await for (final entity in directory.list(followLinks: false)) {
      final name = entity.uri.pathSegments.last;
      if (entity is! File ||
          !name.startsWith('photo-') ||
          !name.endsWith('.json')) {
        continue;
      }
      final data = await _readJson(entity);
      photos.add(
        EvidencePhoto(
          id: data['clientPhotoId'] as String,
          servingId: data['servingId'] as String,
          versionId: data['servingVersionId'] as String,
          capturedAt: DateTime.parse(data['capturedAt'] as String),
          sha256: data['sha256'] as String,
          contentType: data['contentType'] as String,
          sync: PhotoSync.values.byName(data['sync'] as String),
          attempts: data['attempts'] as int,
          retryAt: DateTime.tryParse(data['retryAt'] as String? ?? ''),
          serverId: data['serverId'] as String?,
          reviewState: data['reviewState'] as String?,
          sample: data['sample'] as Map<String, dynamic>?,
        ),
      );
    }
    photos.sort((a, b) => a.capturedAt.compareTo(b.capturedAt));
    return photos;
  }

  @override
  Future<void> addPhoto(EvidencePhoto photo, Uint8List bytes) async {
    final file = await _file('${_photoName(photo.id)}.bin');
    await _replace(file, bytes);
    try {
      await updatePhoto(photo);
    } catch (_) {
      await _delete(file);
      rethrow;
    }
  }

  @override
  Future<Uint8List> bytes(String id) async {
    try {
      final file = await _file('${_photoName(id)}.bin');
      if (await file.length() > servingPhotoMaxBytes) {
        throw const FormatException();
      }
      return await file.readAsBytes();
    } on FileSystemException {
      throw const SchoolFailure('Không đọc được ảnh đã lưu.', status: 422);
    } on FormatException {
      throw const SchoolFailure('Ảnh đã lưu không hợp lệ.', status: 422);
    }
  }

  @override
  Future<void> updatePhoto(EvidencePhoto photo) async {
    final name = _photoName(photo.id);
    await _writeJson(await _file('$name.json'), {
      ...photo.metadata,
      'servingId': photo.servingId,
      'sync': photo.sync.name,
      'attempts': photo.attempts,
      'retryAt': photo.retryAt?.toIso8601String(),
      'serverId': photo.serverId,
      'reviewState': photo.reviewState,
      if (photo.sample != null) 'sample': photo.sample,
    });
    if (photo.sync == PhotoSync.synced) {
      await _delete(await _file('$name.bin'));
    }
  }

  @override
  Future<void> removePhoto(EvidencePhoto photo) async {
    final name = _photoName(photo.id);
    await _delete(await _file('$name.json'));
    await _delete(await _file('$name.bin'));
  }

  @override
  Future<List<ServingReference>> servings() async {
    final directory = await _directory();
    final records = <ServingReference>[];
    await for (final entity in directory.list(followLinks: false)) {
      final name = entity.uri.pathSegments.last;
      if (entity is! File ||
          !name.startsWith('serving-') ||
          !name.endsWith('.json')) {
        continue;
      }
      final data = await _readJson(entity);
      records.add((
        id: data['id'] as String,
        mealDayId: data['mealDayId'] as String,
        classId: data['classId'] as String,
        label: data['label'] as String,
        versionId: data['versionId'] as String,
        version: data['version'] as int,
      ));
    }
    return records;
  }

  @override
  Future<void> rememberServing(ServingReference serving) async {
    if (!isRecordId(serving.id)) throw const FormatException();
    await _writeJson(await _file('serving-${serving.id}.json'), {
      'id': serving.id,
      'mealDayId': serving.mealDayId,
      'classId': serving.classId,
      'label': serving.label,
      'versionId': serving.versionId,
      'version': serving.version,
    });
  }

  @override
  Future<void> setCaptureTarget(EvidenceTarget? target) async {
    final file = await _file('capture.json');
    if (target == null) {
      await _delete(file);
    } else {
      await _writeJson(file, {
        'servingId': target.servingId,
        'versionId': target.versionId,
      });
    }
  }

  @override
  Future<EvidenceTarget?> captureTarget() async {
    final file = await _file('capture.json');
    if (!await file.exists()) return null;
    final data = await _readJson(file);
    return (
      servingId: data['servingId'] as String,
      versionId: data['versionId'] as String,
    );
  }
}
