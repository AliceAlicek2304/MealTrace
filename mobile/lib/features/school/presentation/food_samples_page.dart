import 'dart:async';
import 'dart:typed_data';
import 'package:flutter/material.dart';

import '../domain/school_models.dart';
import '../domain/serving_evidence.dart';
import 'food_sample_form.dart';
import 'kitchen_workflow_widgets.dart';
import 'photo_sync_controller.dart';

class FoodSamplesPage extends StatefulWidget {
  const FoodSamplesPage({super.key, required this.sync, this.serving});
  final PhotoSyncController sync;
  final ServingReference? serving;
  @override
  State<FoodSamplesPage> createState() => _FoodSamplesPageState();
}

class _FoodSamplesPageState extends State<FoodSamplesPage> {
  final search = TextEditingController();
  String code = '';
  int page = 1, total = 0, request = 0, sent = 0;
  bool loading = false, editing = false;
  String? error;
  Map<String, dynamic>? draft;
  List<SchoolRecord> dishes = [], samples = [];
  PhotoSyncController get sync => widget.sync;
  String? get version => widget.serving?.versionId;
  int get sentCount => sync.photos
      .where((p) => p.sample != null && p.sync == PhotoSync.synced)
      .length;

  @override
  void initState() {
    super.initState();
    sent = sentCount;
    sync.addListener(changed);
    load();
  }

  @override
  void dispose() {
    sync.removeListener(changed);
    search.dispose();
    super.dispose();
  }

  void changed() {
    if (!mounted) return;
    if (sent != sentCount) {
      sent = sentCount;
      load();
    } else {
      setState(() {});
    }
  }

  Future<void> load() async {
    final serial = ++request;
    setState(() {
      loading = true;
      error = null;
    });
    try {
      final pending = await sync.store.sampleData('draft');
      final key = version;
      final cached = key == null ? null : await sync.store.sampleData(key);
      if (!mounted || serial != request) return;
      setState(() {
        draft = pending;
        if (cached != null) dishes = SchoolRecord(cached).records('items');
      });
      if (key != null && dishes.isEmpty) {
        final menu = await sync.school.execute(
          SchoolOperation.sampleDishes,
          input: {'servingVersionId': key},
        );
        if (!mounted || serial != request) return;
        setState(() => dishes = menu.records);
        await sync.store.saveSampleData(key, {
          'items': [for (final d in dishes) d.fields],
        });
      }
      if (!mounted || serial != request) return;
      final result = await sync.school.execute(
        SchoolOperation.samples,
        input: {
          if (code.isEmpty) 'servingVersionId': key,
          'code': code,
          'page': page,
        },
      );
      if (!mounted || serial != request) return;
      setState(() {
        samples = result.records;
        total = result.summary.number('total');
      });
    } catch (e) {
      if (mounted && serial == request) {
        setState(
          () => error = e is SchoolFailure ? e.message : 'Không tải được mẫu.',
        );
      }
    } finally {
      if (mounted && serial == request) setState(() => loading = false);
    }
  }

  Future<void> edit([Map<String, dynamic>? data]) async {
    if (editing) return;
    setState(() => editing = true);
    try {
      final old = await sync.store.sampleData('draft');
      if (!mounted) return;
      if (old != null && sync.photos.any((p) => p.id == old['clientPhotoId'])) {
        await sync.store.saveSampleData('draft', null);
        await sync.store.saveSamplePreview(null);
        if (mounted) {
          workflowNotice(context, 'Mẫu này đã có trong danh sách đồng bộ.');
        }
        return;
      }
      if (old != null && data != null) {
        workflowNotice(context, 'Hãy hoàn tất hoặc bỏ bản nháp hiện có trước.');
        return;
      }
      final next = old ?? data;
      if (next == null) return;
      if (old == null) {
        await sync.store.saveSamplePreview(null);
        await sync.store.saveSampleData('draft', next);
      }
      if (!mounted) return;
      final done = await openWorkflow<bool>(
        context,
        FoodSampleForm(sync: sync, draft: next),
      );
      if (mounted &&
          done == true &&
          sync.photos.any((p) => p.id == next['clientPhotoId'])) {
        workflowNotice(
          context,
          'Đã lưu mẫu trên máy. Kiểm tra trạng thái đồng bộ trong danh sách.',
        );
      }
    } catch (e) {
      if (mounted) workflowError(context, e);
    } finally {
      if (mounted) {
        setState(() => editing = false);
        await load();
      }
    }
  }

  void filter(String value) {
    code = value.trim().toUpperCase();
    page = 1;
    samples = [];
    total = 0;
    load();
  }

  Future<void> local(EvidencePhoto photo) async {
    try {
      final bytes = await sync.store.bytes(photo.id);
      if (!mounted) return;
      final data = photo.sample!;
      final failed =
          photo.sync == PhotoSync.failed || photo.sync == PhotoSync.conflict;
      final replace = photo.reviewState == 'SAMPLE_CODE_EXISTS';
      final retry = await showDialog<bool>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(data['code'].toString()),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                Image.memory(bytes, cacheWidth: 800),
                Text(data['label'].toString()),
                if (data['additional'] != true)
                  Text(
                    "${data['quantity']} ${data['unit']} · ${data['location']}",
                  ),
                if (replace)
                  const Text(
                    'Mã trùng. Đổi mã, dán nhãn mới và chụp lại trước khi gửi.',
                  ),
                if (failed && !replace)
                  const Text(
                    'Gửi lỗi. Kiểm tra lại hồ sơ trước khi bỏ ảnh khỏi hàng đợi.',
                  ),
              ],
            ),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(ctx),
              child: const Text('Đóng'),
            ),
            if (failed)
              TextButton(
                onPressed: () => Navigator.pop(ctx, true),
                child: Text(replace ? 'Đổi mã và chụp lại' : 'Bỏ ảnh lỗi'),
              ),
          ],
        ),
      );
      if (!mounted || retry != true) return;
      if (replace) {
        if (draft != null) {
          workflowNotice(context, 'Hãy xử lý bản nháp trước.');
          return;
        }
        final replacement = newSampleDraft(SchoolRecord(data));
        await sync.store.saveSamplePreview(null);
        await sync.store.saveSampleData('draft', {
          ...data,
          'code': replacement['code'],
          'clientPhotoId': replacement['clientPhotoId'],
          'clientSampleId': replacement['clientSampleId'],
        });
      }
      await sync.remove(photo);
      if (mounted && replace) await edit();
    } catch (e) {
      if (mounted) workflowError(context, e);
    }
  }

  Future<void> detail(String id) async {
    final extra = await openWorkflow<SchoolRecord>(
      context,
      SampleDetailPage(sync: sync, id: id),
    );
    if (!mounted) return;
    if (extra != null) {
      await edit(newSampleDraft(extra, extra: true));
    } else {
      await load();
    }
  }

  Widget dishCard(SchoolRecord dish, List<EvidencePhoto> pending) {
    final id = dish.text('servedDishId');
    final active = samples
        .where((s) => s.text('servedDishId') == id && s['disposedAt'] == null)
        .length;
    final waiting = pending
        .where(
          (p) =>
              p.sample?['servedDishId'] == id &&
              p.sample?['additional'] != true,
        )
        .length;
    final exists = active + waiting > 0;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              dish.text('dishName'),
              style: Theme.of(context).textTheme.titleMedium,
            ),
            if (!loading && error == null && total <= 20)
              Text(
                active == 0 ? 'Chưa có hộp đang lưu' : 'Đang lưu $active hộp',
              ),
            if (waiting > 0) Text('$waiting hộp chưa đồng bộ'),
            const SizedBox(height: 6),
            OutlinedButton.icon(
              onPressed: editing || draft != null
                  ? null
                  : () => edit(newSampleDraft(dish)),
              icon: const Icon(Icons.add),
              label: Text(exists ? 'Thêm hộp khác' : 'Tạo mẫu'),
            ),
          ],
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final pending = sync.photos.reversed
        .where(
          (x) =>
              x.sample != null &&
              x.sync != PhotoSync.synced &&
              (code.isNotEmpty
                  ? x.sample!['code'].toString().contains(code)
                  : version == null || x.versionId == version),
        )
        .toList();
    return SafeArea(
      child: RefreshIndicator(
        onRefresh: load,
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.all(16),
          children: [
            if (widget.serving case final s?)
              Text(
                '${s.label} · Bản ${s.version}',
                style: Theme.of(context).textTheme.titleMedium,
              ),
            const SizedBox(height: 10),
            TextField(
              controller: search,
              textCapitalization: TextCapitalization.characters,
              textInputAction: TextInputAction.search,
              onSubmitted: filter,
              decoration: InputDecoration(
                labelText: 'Tìm mã mẫu của mọi bữa',
                prefixIcon: IconButton(
                  onPressed: () => filter(search.text),
                  icon: const Icon(Icons.search),
                ),
                suffixIcon: IconButton(
                  onPressed: () {
                    search.clear();
                    filter('');
                  },
                  icon: const Icon(Icons.clear),
                ),
              ),
            ),
            if (loading) const LinearProgressIndicator(),
            if (draft != null)
              Card(
                child: ListTile(
                  title: Text("Nháp · ${draft!['code']}"),
                  subtitle: Text("${draft!['dishName']} · ${draft!['label']}"),
                  onTap: editing ? null : () => edit(),
                  trailing: const Icon(Icons.edit_outlined),
                ),
              ),
            if (code.isEmpty && version != null) ...[
              const SizedBox(height: 12),
              for (final dish in dishes) dishCard(dish, pending),
              if (dishes.isEmpty && !loading)
                const Text(
                  'Chưa có món trên máy. Kết nối mạng và tải lại hồ sơ.',
                ),
            ],
            if (version == null && code.isEmpty)
              const Text('Mở hồ sơ phục vụ của một bữa để tạo mẫu.'),
            if (error != null)
              ListTile(
                title: Text(error!),
                trailing: IconButton(
                  onPressed: load,
                  icon: const Icon(Icons.refresh),
                ),
              ),
            for (final photo in pending)
              Card(
                child: ListTile(
                  leading: const Icon(Icons.cloud_upload_outlined),
                  title: Text(photo.sample!['code'].toString()),
                  subtitle: Text(
                    "${photo.sample!['dishName']} · ${sync.uploadingId == photo.id ? 'Đang gửi' : switch (photo.sync) {
                            PhotoSync.retry => 'Sẽ tự gửi lại',
                            PhotoSync.failed => 'Gửi lỗi',
                            PhotoSync.conflict => 'Xung đột · Kiểm tra',
                            _ => 'Chờ gửi',
                          }}",
                  ),
                  onTap: () => local(photo),
                ),
              ),
            const SizedBox(height: 12),
            Text(
              'Đã đồng bộ · $total',
              style: Theme.of(context).textTheme.titleMedium,
            ),
            if (samples.isEmpty && !loading && error == null)
              const Text('Không có mẫu phù hợp.'),
            for (final s in samples)
              Card(
                child: ListTile(
                  title: Text(s.text('code')),
                  subtitle: Text(
                    "${s.text('dishName')} · ${s['disposedAt'] == null ? 'Đang lưu' : 'Đã hủy'}\n${s.text('location')} · ${shortDate(s.text('date'))}",
                  ),
                  trailing: const Icon(Icons.chevron_right),
                  onTap: () => detail(s.text('id')),
                ),
              ),
            if (total > 20)
              Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  IconButton(
                    onPressed: page == 1 || loading
                        ? null
                        : () {
                            page--;
                            load();
                          },
                    icon: const Icon(Icons.chevron_left),
                  ),
                  Text('Trang $page'),
                  IconButton(
                    onPressed: page * 20 >= total || loading
                        ? null
                        : () {
                            page++;
                            load();
                          },
                    icon: const Icon(Icons.chevron_right),
                  ),
                ],
              ),
          ],
        ),
      ),
    );
  }
}

class SampleDetailPage extends StatefulWidget {
  const SampleDetailPage({super.key, required this.sync, required this.id});
  final PhotoSyncController sync;
  final String id;
  @override
  State<SampleDetailPage> createState() => _SampleDetailPageState();
}

class _SampleDetailPageState extends State<SampleDetailPage> {
  late Future<SchoolResult> data = load();
  bool busy = false;
  final images = <String, Future<Uint8List>>{};
  Future<SchoolResult> load() => widget.sync.school.execute(
    SchoolOperation.sampleDetail,
    context: {'id': widget.id},
  );
  Future<Uint8List> image(String photo) => images.putIfAbsent(photo, () async {
    final result = await widget.sync.school.execute(
      SchoolOperation.sampleImage,
      context: {'id': widget.id, 'photoId': photo},
    );
    return result.bytes ?? (throw const SchoolFailure('Không đọc được ảnh.'));
  });

  Future<void> disposeBox(String code) async {
    var reason = '';
    final confirmed = await showDialog<String>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text('Xác nhận hủy $code?'),
        content: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              const Text(
                'Chỉ xác nhận khi đã hủy mẫu vật lý. Lịch sử và ảnh vẫn được giữ.',
              ),
              TextField(
                onChanged: (value) => reason = value.trim(),
                maxLength: 500,
                decoration: const InputDecoration(labelText: 'Lý do hủy'),
              ),
            ],
          ),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx),
            child: const Text('Quay lại'),
          ),
          FilledButton(
            onPressed: () {
              if (reason.isNotEmpty) {
                Navigator.pop(ctx, reason);
              }
            },
            child: const Text('Đã hủy mẫu'),
          ),
        ],
      ),
    );
    if (confirmed == null || !mounted) return;
    setState(() => busy = true);
    try {
      await widget.sync.school.execute(
        SchoolOperation.disposeSample,
        context: {'id': widget.id},
        input: {'reason': confirmed},
      );
    } catch (e) {
      if (mounted) workflowError(context, e);
    } finally {
      if (mounted) {
        setState(() {
          data = load();
          busy = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Chi tiết mẫu')),
    body: SafeArea(
      child: FutureBuilder<SchoolResult>(
        future: data,
        builder: (context, snapshot) => WorkflowResultView(
          snapshot: snapshot,
          onRetry: () => setState(() {
            images.clear();
            data = load();
          }),
          builder: (result) {
            final item = result.summary;
            final s = item.record('sample')!;
            return ListView(
              padding: const EdgeInsets.all(16),
              children: [
                SelectableText(
                  s.text('code'),
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                Text(
                  "${s.text('dishName')} · ${s.text('quantity')} ${s.text('unit')}",
                ),
                Text(
                  "${s.text('className')} · ${mealName(s.text('mealType'))} · ${shortDate(s.text('date'))} · Bản ${s.number('version')}",
                ),
                const Divider(),
                Text(
                  "Người lấy · ${s.text('takenBy')} · ${schoolTimestamp(s.text('takenAt'))}",
                ),
                Text("Vị trí · ${s.text('location')}"),
                if (s.text('note').isNotEmpty) Text(s.text('note')),
                for (final pic in item.records('photos')) ...[
                  const SizedBox(height: 12),
                  Text("Ảnh chụp · ${schoolTimestamp(pic.text('capturedAt'))}"),
                  FutureBuilder<Uint8List>(
                    future: image(pic.text('id')),
                    builder: (context, snap) => snap.hasData
                        ? InteractiveViewer(
                            child: Image.memory(
                              snap.data!,
                              cacheWidth: 1280,
                              height: 260,
                            ),
                          )
                        : snap.hasError
                        ? const Text('Không tải được ảnh')
                        : const LinearProgressIndicator(),
                  ),
                ],
                const Divider(),
                Text(
                  'Nguồn nguyên liệu',
                  style: Theme.of(context).textTheme.titleMedium,
                ),
                if (item.records('sources').isEmpty)
                  const Text('Chưa ghi nhận nguồn.'),
                for (final line in item.records('sources'))
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text(
                      "${line.text('ingredient')} · ${line.text('quantity')} ${line.text('unit')}",
                    ),
                    subtitle: Text(
                      line['supplier'] == null
                          ? "Thiếu nguồn · ${line.text('gapReason')}"
                          : [
                              line.text('supplier'),
                              line.text('deliveryRef'),
                              line.text('lotRef'),
                            ].where((v) => v.isNotEmpty).join(' · '),
                    ),
                  ),
                if (s['disposedAt'] == null) ...[
                  OutlinedButton.icon(
                    onPressed: busy ? null : () => Navigator.pop(context, s),
                    icon: const Icon(Icons.camera_alt_outlined),
                    label: const Text('Thêm ảnh mẫu'),
                  ),
                  TextButton(
                    onPressed: busy ? null : () => disposeBox(s.text('code')),
                    child: const Text('Xác nhận hủy mẫu'),
                  ),
                ] else
                  Text(
                    "Đã hủy · ${schoolTimestamp(s.text('disposedAt'))} · ${s.text('disposedBy')}\n${s.text('disposalReason')}",
                  ),
              ],
            );
          },
        ),
      ),
    ),
  );
}
