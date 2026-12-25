import 'dart:math';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';
import 'package:uuid/uuid.dart';

import '../domain/school_models.dart';
import '../domain/serving_evidence.dart';
import 'kitchen_workflow_widgets.dart';
import 'photo_sync_controller.dart';

String newSampleCode(DateTime now) {
  const chars = '23456789ABCDEFGHJKLMNPQRSTUVWXYZ';
  final random = Random.secure();
  final date = now
      .toUtc()
      .add(const Duration(hours: 7))
      .toIso8601String()
      .substring(2, 10)
      .replaceAll('-', '');
  final tag = List.generate(
    8,
    (_) => chars[random.nextInt(chars.length)],
  ).join();
  return 'MT-$date-$tag';
}

class FoodSampleForm extends StatefulWidget {
  const FoodSampleForm({super.key, required this.sync, required this.draft});
  final PhotoSyncController sync;
  final Map<String, dynamic> draft;
  @override
  State<FoodSampleForm> createState() => _FoodSampleFormState();
}

class _FoodSampleFormState extends State<FoodSampleForm> {
  late final draft = widget.draft;
  late final amount = TextEditingController(
    text: draft['quantity']?.toString(),
  );
  late final location = TextEditingController(
    text: draft['location']?.toString(),
  );
  late final note = TextEditingController(text: draft['note']?.toString());
  bool busy = true;
  Uint8List? preview;
  bool get extra => draft['additional'] == true;
  ServingDeviceStore get store => widget.sync.store;

  @override
  void initState() {
    super.initState();
    restore();
  }

  @override
  void dispose() {
    amount.dispose();
    location.dispose();
    note.dispose();
    super.dispose();
  }

  Future<void> restore() async {
    try {
      preview = await store.samplePreview();
      if (draft['cameraPending'] == true) {
        final lost = await ImagePicker().retrieveLostData();
        final file = lost.files?.firstOrNull;
        if (file != null) await keepPhoto(file);
        draft['cameraPending'] = false;
        await persist();
      }
    } catch (e) {
      if (mounted) workflowError(context, e);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  Future<void> keepPhoto(XFile file) async {
    if (await file.length() > servingPhotoMaxBytes) {
      throw const SchoolFailure('Ảnh vượt quá 10 MB.');
    }
    final bytes = await file.readAsBytes();
    if (!widget.sync.active()) return;
    draft['capturedAt'] = (await file.lastModified()).toUtc().toIso8601String();
    await store.saveSamplePreview(bytes);
    preview = bytes;
    draft['cameraPending'] = false;
    await store.saveSampleData('draft', draft);
  }

  Future<void> run(Future<void> Function() action) async {
    if (busy || !widget.sync.active()) return;
    setState(() => busy = true);
    try {
      await action();
    } catch (e) {
      if (mounted) workflowError(context, e);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  Future<void> persist() async {
    if (!extra) {
      draft['quantity'] = amount.text.trim();
      draft['location'] = location.text.trim();
      draft['note'] = note.text.trim();
    }
    await store.saveSampleData('draft', draft);
  }

  Future<void> capture() => run(() async {
    if (await store.captureTarget() != null) {
      throw const SchoolFailure(
        'Khôi phục ảnh bữa ăn đang chờ trước khi chụp mẫu.',
      );
    }
    draft['cameraPending'] = true;
    await persist();
    final file = await ImagePicker().pickImage(
      source: ImageSource.camera,
      maxWidth: 2160,
      maxHeight: 2160,
      imageQuality: 88,
    );
    if (file != null) await keepPhoto(file);
    draft['cameraPending'] = false;
    await persist();
  });

  Future<void> clear() async {
    await store.saveSampleData('draft', null);
    await store.saveSamplePreview(null);
    if (mounted) Navigator.pop(context, true);
  }

  Future<void> save() => run(() async {
    await persist();
    final qty = double.tryParse(amount.text.trim().replaceAll(',', '.'));
    if (!extra &&
        (qty == null ||
            !qty.isFinite ||
            qty <= 0 ||
            qty > 1000000 ||
            location.text.trim().isEmpty)) {
      throw const SchoolFailure(
        'Nhập lượng từ trên 0 đến 1.000.000 và vị trí bảo quản.',
      );
    }
    if (preview == null || draft['capturedAt'] == null) {
      throw const SchoolFailure('Chụp ảnh hộp có nhãn trước khi gửi.');
    }
    await widget.sync.add(
      (servingId: draft['servingId'], versionId: draft['servingVersionId']),
      preview!,
      DateTime.parse(draft['capturedAt'].toString()),
      sample: {...draft, if (!extra) 'quantity': qty},
    );
    await clear();
  });

  Future<void> pickTime() async {
    final local = DateTime.parse(
      draft['takenAt'].toString(),
    ).toUtc().add(const Duration(hours: 7));
    final now = DateTime.now().toUtc().add(const Duration(hours: 7));
    final day = await showDatePicker(
      context: context,
      initialDate: local,
      firstDate: DateTime(2000),
      lastDate: now,
    );
    if (!mounted || day == null) return;
    final time = await showTimePicker(
      context: context,
      initialTime: TimeOfDay.fromDateTime(local),
    );
    if (!mounted || time == null) return;
    final taken = DateTime.utc(
      day.year,
      day.month,
      day.day,
      time.hour,
      time.minute,
    ).subtract(const Duration(hours: 7));
    if (taken.isAfter(DateTime.now())) {
      workflowNotice(context, 'Giờ lấy mẫu không được ở tương lai.');
      return;
    }
    setState(() => draft['takenAt'] = taken.toIso8601String());
    await persist();
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !busy,
    child: Scaffold(
      appBar: AppBar(title: Text(extra ? 'Thêm ảnh mẫu' : 'Ghi nhận mẫu')),
      body: SafeArea(
        child: AbsorbPointer(
          absorbing: busy,
          child: ListView(
            padding: const EdgeInsets.all(16),
            children: [
              Text(
                draft['dishName'].toString(),
                style: Theme.of(context).textTheme.titleLarge,
              ),
              Text(draft['label']?.toString() ?? ''),
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    children: [
                      const Text('Mã trên nhãn hộp'),
                      SelectableText(
                        draft['code'].toString(),
                        style: Theme.of(context).textTheme.titleMedium,
                      ),
                      if (!extra)
                        const Text(
                          'Ghi mã này lên hộp trước khi chụp.',
                          textAlign: TextAlign.center,
                        ),
                    ],
                  ),
                ),
              ),
              if (preview != null)
                Image.memory(
                  preview!,
                  height: 220,
                  cacheWidth: 800,
                  errorBuilder: (_, _, _) =>
                      const Text('Ảnh không đọc được. Hãy chụp lại.'),
                ),
              OutlinedButton.icon(
                onPressed: capture,
                icon: const Icon(Icons.camera_alt_outlined),
                label: Text(preview == null ? 'Chụp hộp mẫu' : 'Chụp lại'),
              ),
              if (!extra) ...[
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Lấy mẫu theo giờ Việt Nam'),
                  subtitle: Text(schoolTimestamp(draft['takenAt'].toString())),
                  trailing: const Icon(Icons.edit_calendar),
                  onTap: pickTime,
                ),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: amount,
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        decoration: const InputDecoration(
                          labelText: 'Lượng mẫu',
                        ),
                      ),
                    ),
                    const SizedBox(width: 16),
                    DropdownButton<String>(
                      value: draft['unit'].toString(),
                      items: [
                        for (final u in ['g', 'ml'])
                          DropdownMenuItem(value: u, child: Text(u)),
                      ],
                      onChanged: (v) => setState(() => draft['unit'] = v),
                    ),
                  ],
                ),
                TextField(
                  controller: location,
                  maxLength: 120,
                  decoration: const InputDecoration(
                    labelText: 'Vị trí bảo quản',
                    hintText: 'Tủ 1 · Ngăn 2',
                  ),
                ),
                TextField(
                  controller: note,
                  maxLength: 500,
                  decoration: const InputDecoration(
                    labelText: 'Ghi chú (tùy chọn)',
                  ),
                ),
              ],
              if (busy) const LinearProgressIndicator(),
              FilledButton(onPressed: save, child: const Text('Lưu và gửi')),
              TextButton(
                onPressed: () => run(() async {
                  await persist();
                  if (context.mounted) Navigator.pop(context);
                }),
                child: const Text('Lưu nháp'),
              ),
              TextButton(
                onPressed: () async {
                  final ok = await showDialog<bool>(
                    context: context,
                    builder: (ctx) => AlertDialog(
                      title: const Text('Bỏ nháp và ảnh chưa gửi?'),
                      actions: [
                        TextButton(
                          onPressed: () => Navigator.pop(ctx, false),
                          child: const Text('Quay lại'),
                        ),
                        FilledButton(
                          onPressed: () => Navigator.pop(ctx, true),
                          child: const Text('Bỏ nháp'),
                        ),
                      ],
                    ),
                  );
                  if (ok == true && mounted) await run(clear);
                },
                child: const Text('Bỏ nháp'),
              ),
            ],
          ),
        ),
      ),
    ),
  );
}

Map<String, dynamic> newSampleDraft(SchoolRecord item, {bool extra = false}) {
  final now = DateTime.now().toUtc();
  return {
    'clientSampleId': extra ? item.text('id') : const Uuid().v4(),
    'clientPhotoId': const Uuid().v4(),
    'servingId': item.text('servingId'),
    'servingVersionId': item.text('servingVersionId'),
    'servedDishId': item.text('servedDishId'),
    'dishName': item.text('dishName'),
    'code': extra ? item.text('code') : newSampleCode(now),
    'additional': extra,
    'takenAt': now.toIso8601String(),
    'unit': 'g',
    'label':
        "${item.text('className')} · ${mealName(item.text('mealType'))} · ${shortDate(item.text('date'))} · Bản ${item.number('version')}",
  };
}
