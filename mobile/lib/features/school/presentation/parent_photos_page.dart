import 'dart:typed_data';

import 'package:flutter/material.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/school_models.dart';
import 'kitchen_workflow_widgets.dart';
import 'school_controller.dart';

class ParentPhotosPage extends StatefulWidget {
  const ParentPhotosPage({super.key, required this.controller});
  final SchoolController controller;

  @override
  State<ParentPhotosPage> createState() => _ParentPhotosPageState();
}

class _ParentPhotosPageState extends State<ParentPhotosPage> {
  SchoolRecord? child;
  late Future<SchoolResult> roster = loadChildren();
  Future<SchoolResult>? request;
  String to = schoolToday();
  late String from = DateTime.parse(
    '${to}T00:00:00Z',
  ).subtract(const Duration(days: 6)).toIso8601String().substring(0, 10);
  late String appliedFrom = from;
  late String appliedTo = to;

  Future<SchoolResult> loadChildren() async {
    final result = await widget.controller.execute(SchoolOperation.children);
    if (mounted) {
      setState(() {
        child = result.records.firstOrNull;
        request = child == null ? null : loadPhotos();
      });
    }
    return result;
  }

  Future<SchoolResult> loadPhotos() => widget.controller.execute(
    SchoolOperation.parentPhotos,
    context: {'studentId': child!.text('studentId')},
    input: {'from': appliedFrom, 'to': appliedTo},
  );

  void filter() {
    final days =
        DateTime.parse(
          '${to}T00:00:00Z',
        ).difference(DateTime.parse('${from}T00:00:00Z')).inDays +
        1;
    if (days < 1 || days > 31) {
      workflowNotice(context, 'Chọn khoảng từ 1 đến 31 ngày.');
      return;
    }
    setState(() {
      appliedFrom = from;
      appliedTo = to;
      request = loadPhotos();
    });
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Ảnh bữa ăn')),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          FutureBuilder<SchoolResult>(
            future: roster,
            builder: (context, snapshot) => WorkflowResultView(
              snapshot: snapshot,
              onRetry: () => setState(() {
                roster = loadChildren();
              }),
              builder: (result) {
                final selected = child;
                if (selected == null) {
                  return const MealEmpty('Chưa có trẻ được liên kết.');
                }
                return Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    DropdownButtonFormField<String>(
                      initialValue: selected.text('studentId'),
                      isExpanded: true,
                      decoration: const InputDecoration(labelText: 'Trẻ'),
                      items: [
                        for (final item in result.records)
                          DropdownMenuItem(
                            value: item.text('studentId'),
                            child: Text(
                              item.title,
                              overflow: TextOverflow.ellipsis,
                            ),
                          ),
                      ],
                      onChanged: (id) => setState(() {
                        child = result.records.firstWhere(
                          (item) => item.text('studentId') == id,
                        );
                        request = loadPhotos();
                      }),
                    ),
                    ExpansionTile(
                      title: const Text('Khoảng ngày'),
                      children: [
                        WorkflowDate(
                          label: 'Từ ngày',
                          value: from,
                          onChanged: (value) => setState(() => from = value),
                        ),
                        WorkflowDate(
                          label: 'Đến ngày',
                          value: to,
                          onChanged: (value) => setState(() => to = value),
                        ),
                        TextButton(
                          onPressed: filter,
                          child: const Text('Xem ảnh'),
                        ),
                      ],
                    ),
                    Text('${shortDate(appliedFrom)} – ${shortDate(appliedTo)}'),
                    FutureBuilder<SchoolResult>(
                      key: ValueKey((
                        selected.text('studentId'),
                        appliedFrom,
                        appliedTo,
                      )),
                      future: request,
                      builder: (context, photos) => WorkflowResultView(
                        snapshot: photos,
                        onRetry: () => setState(() {
                          request = loadPhotos();
                        }),
                        builder: (loaded) => Column(
                          children: [
                            if (loaded.records.isEmpty)
                              const MealEmpty(
                                'Chưa có ảnh bữa ăn đã duyệt trong khoảng ngày này.',
                              ),
                            for (final photo in loaded.records)
                              WorkflowCard(
                                title:
                                    "${mealName(photo.text('mealType'))} · ${shortDate(photo.text('mealDate'))}",
                                subtitle: schoolTimestamp(
                                  photo.text('capturedAt'),
                                ),
                                onTap: () => openWorkflow<void>(
                                  context,
                                  _PrivatePhotoPage(
                                    controller: widget.controller,
                                    studentId: selected.text('studentId'),
                                    photo: photo,
                                  ),
                                ),
                              ),
                          ],
                        ),
                      ),
                    ),
                  ],
                );
              },
            ),
          ),
        ],
      ),
    ),
  );
}

class _PrivatePhotoPage extends StatefulWidget {
  const _PrivatePhotoPage({
    required this.controller,
    required this.studentId,
    required this.photo,
  });
  final SchoolController controller;
  final String studentId;
  final SchoolRecord photo;

  @override
  State<_PrivatePhotoPage> createState() => _PrivatePhotoPageState();
}

class _PrivatePhotoPageState extends State<_PrivatePhotoPage> {
  late Future<SchoolResult> request = load();
  Future<SchoolResult> load() => widget.controller.execute(
    SchoolOperation.parentPhotoContent,
    context: {
      'studentId': widget.studentId,
      'photoId': widget.photo.text('id'),
    },
  );

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(mealName(widget.photo.text('mealType')))),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          MealSectionTitle(shortDate(widget.photo.text('mealDate'))),
          FutureBuilder<SchoolResult>(
            future: request,
            builder: (context, snapshot) => WorkflowResultView(
              snapshot: snapshot,
              onRetry: () => setState(() {
                request = load();
              }),
              builder: (result) {
                final bytes = result.bytes;
                return bytes == null
                    ? const MealEmpty('Không tải được ảnh.')
                    : _PrivateImage(key: ObjectKey(bytes), bytes: bytes);
              },
            ),
          ),
        ],
      ),
    ),
  );
}

class _PrivateImage extends StatefulWidget {
  const _PrivateImage({super.key, required this.bytes});
  final Uint8List bytes;

  @override
  State<_PrivateImage> createState() => _PrivateImageState();
}

class _PrivateImageState extends State<_PrivateImage> {
  late final image = ResizeImage(
    MemoryImage(widget.bytes),
    width: 1440,
    allowUpscaling: false,
  );

  @override
  void dispose() {
    image.evict();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Image(
    image: image,
    fit: BoxFit.contain,
    semanticLabel: 'Ảnh bữa ăn đã duyệt',
    errorBuilder: (context, error, stack) =>
        const MealEmpty('Định dạng ảnh không hợp lệ.'),
  );
}
