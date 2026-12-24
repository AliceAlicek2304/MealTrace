import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../core/presentation/meal_widgets.dart';
import '../domain/school_models.dart';
import '../domain/serving_draft.dart';
import '../domain/serving_evidence.dart';
import 'cooking_page.dart';
import 'kitchen_workflow_widgets.dart';
import 'photo_sync_controller.dart';
import 'school_controller.dart';
import 'serving_editor.dart';
import 'serving_photo_page.dart';

class KitchenServingPage extends StatefulWidget {
  const KitchenServingPage({
    super.key,
    required this.school,
    required this.sync,
  });
  final SchoolController school;
  final PhotoSyncController sync;

  @override
  State<KitchenServingPage> createState() => _KitchenServingPageState();
}

class _KitchenServingPageState extends State<KitchenServingPage> {
  String date = schoolToday();
  late Future<SchoolResult> sessions = _load();
  late Future<List<ServingReference>> remembered = widget.sync.store.servings();
  final lookup = TextEditingController();
  bool preparing = false;

  Future<SchoolResult> _load() => widget.school.execute(
    SchoolOperation.kitchenSettlements,
    input: {'date': date},
  );

  @override
  void dispose() {
    lookup.dispose();
    super.dispose();
  }

  Future<void> openRecord(String id, {ServingReference? reference}) async {
    await openWorkflow<void>(
      context,
      _ServingRecordPage(
        school: widget.school,
        sync: widget.sync,
        id: id,
        reference: reference,
      ),
    );
    if (mounted) {
      setState(() {
        remembered = widget.sync.store.servings();
      });
    }
  }

  Future<void> openClass(SchoolRecord day, SchoolRecord classroom) async {
    if (preparing) return;
    setState(() => preparing = true);
    try {
      final dayId = day.text('mealDayId');
      final classId = classroom.text('classId');
      final mealDate = day.text('date');
      final label =
          "${classroom.text('className')} · ${mealName(day.text('sessionType'))} · ${shortDate(mealDate)}";
      final existing = await findServing(dayId, classId);
      if (!mounted) return;
      if (existing != null) {
        final reference = (
          id: existing.text('id'),
          mealDayId: dayId,
          classId: classId,
          label: label,
          versionId: existing.text('versionId'),
          version: existing.number('version'),
        );
        await openRecord(reference.id, reference: reference);
        return;
      }
      if (!day.flag('isAcknowledged')) {
        throw const SchoolFailure(
          'Vào Tiếp nhận suất ăn để xác nhận bản hiện hành, sau đó tải lại.',
        );
      }
      if (!classroom.flag('isPreparationLocked') &&
          !day.flag('isPreparationLocked')) {
        throw const SchoolFailure(
          'Vào Tiếp nhận suất ăn, khóa chế biến cho lớp hoặc cả bữa rồi tải lại.',
        );
      }
      final results = await Future.wait([
        widget.school.execute(
          SchoolOperation.portions,
          context: {'dayId': dayId},
        ),
        widget.school.execute(
          SchoolOperation.menus,
          input: {'from': mealDate, 'to': mealDate},
        ),
      ]);
      final portion = results[0].records
          .where((item) => item.text('classId') == classId)
          .firstOrNull;
      final menu = results[1].records
          .where(
            (item) =>
                item.text('mealDayId') == dayId &&
                item.text('publishedVersionId').isNotEmpty,
          )
          .firstOrNull;
      final settlementId = portion?.text('settlementId') ?? '';
      if (settlementId.isEmpty ||
          day.text('snapshotToken').isEmpty ||
          portion?.number('version') != classroom.number('version')) {
        throw const SchoolFailure(
          'Bản chốt suất đã thay đổi. Tải lại phiên ăn rồi thử lại.',
        );
      }
      if (menu == null) {
        throw const SchoolFailure('Phiên ăn chưa có thực đơn công bố.');
      }
      final detail = await widget.school.execute(
        SchoolOperation.menuDetail,
        context: {'id': menu.text('id')},
        input: {'version': menu.number('publishedVersion')},
      );
      final currentMenu = detail.summary.record('latest');
      if (currentMenu == null ||
          currentMenu.text('versionId') != menu.text('publishedVersionId')) {
        throw const SchoolFailure(
          'Không tải được đúng phiên bản thực đơn đã công bố.',
        );
      }
      final dishes = currentMenu.records('dishes');
      if (dishes.isEmpty) {
        throw const SchoolFailure('Thực đơn chưa có món để ghi nhận.');
      }
      if (!mounted) return;
      final savedRecord = await openWorkflow<SchoolRecord>(
        context,
        CookingPage(
          controller: widget.school,
          title: label,
          date: mealDate,
          settledCount: classroom.number('appliedCount'),
          creation: {
            'mealDayId': dayId,
            'classId': classId,
            'menuVersionId': currentMenu.text('versionId'),
            'settlementId': settlementId,
            'snapshotToken': day.text('snapshotToken'),
          },
          dishes: [
            for (final dish in dishes)
              ServingDishDraft(dish.text('recipeName'), {
                'plannedRecipeVersionId': dish.text('recipeVersionId'),
                'actualRecipeVersionId': dish.text('recipeVersionId'),
              }),
          ],
        ),
      );
      if (!mounted || savedRecord == null) return;
      final reference = (
        id: savedRecord.text('id'),
        mealDayId: dayId,
        classId: classId,
        label: label,
        versionId: savedRecord.text('versionId'),
        version: savedRecord.number('version'),
      );
      var rememberedOnDevice = true;
      try {
        await widget.sync.store.rememberServing(reference);
      } catch (_) {
        rememberedOnDevice = false;
      }
      if (!mounted) return;
      workflowNotice(
        context,
        rememberedOnDevice
            ? 'Đã ghi nhận phục vụ.'
            : 'Đã lưu phục vụ. Hãy sao chép mã hồ sơ để mở lại.',
      );
      await openRecord(reference.id, reference: reference);
    } catch (error) {
      if (mounted) workflowError(context, error);
    } finally {
      if (mounted) setState(() => preparing = false);
    }
  }

  Future<SchoolRecord?> findServing(String dayId, String classId) async {
    try {
      return (await widget.school.execute(
        SchoolOperation.servingLookup,
        input: {'mealDayId': dayId, 'classId': classId},
      )).summary;
    } on SchoolFailure catch (failure) {
      if (failure.status == 404) return null;
      rethrow;
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Chế biến và phục vụ'),
      actions: [
        IconButton(
          tooltip: 'Tải lại phiên ăn',
          icon: const Icon(Icons.refresh),
          onPressed: preparing
              ? null
              : () => setState(() {
                  sessions = _load();
                }),
        ),
        IconButton(
          tooltip: 'Ảnh minh chứng trên máy',
          icon: const Icon(Icons.photo_library_outlined),
          onPressed: () =>
              openWorkflow<void>(context, ServingPhotoPage(sync: widget.sync)),
        ),
      ],
    ),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          WorkflowDate(
            label: 'Ngày ăn',
            value: date,
            onChanged: (value) => setState(() {
              date = value;
              sessions = _load();
            }),
          ),
          if (preparing) const LinearProgressIndicator(),
          FutureBuilder<SchoolResult>(
            future: sessions,
            builder: (context, snapshot) => WorkflowResultView(
              snapshot: snapshot,
              onRetry: () => setState(() {
                sessions = _load();
              }),
              builder: (result) => Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  if (result.records.isEmpty)
                    const MealEmpty('Chưa có phiên ăn đã chốt trong ngày.'),
                  for (final day in result.records)
                    ExpansionTile(
                      title: Text(mealName(day.text('sessionType'))),
                      subtitle: Text(
                        "${day.records('classes').length} lớp · ${day.number('appliedPortions')} suất đã chốt\n${day.flag('isAcknowledged') ? 'Đã tiếp nhận' : 'Cần tiếp nhận bản hiện hành'}",
                      ),
                      children: [
                        for (final classroom in day.records('classes'))
                          WorkflowCard(
                            title: classroom.text('className'),
                            subtitle: [
                              "${classroom.number('appliedCount')} suất",
                              if (classroom.flag('hasServing'))
                                'Xem hồ sơ phục vụ'
                              else if (!day.flag('isAcknowledged'))
                                'Chưa tiếp nhận'
                              else if (classroom.flag('isPreparationLocked') ||
                                  day.flag('isPreparationLocked'))
                                'Chọn nguồn và ghi phục vụ'
                              else
                                'Chưa khóa chế biến',
                            ].join(' · '),
                            onTap: preparing
                                ? null
                                : () => openClass(day, classroom),
                          ),
                      ],
                    ),
                ],
              ),
            ),
          ),
          FutureBuilder<List<ServingReference>>(
            future: remembered,
            builder: (context, snapshot) {
              if (snapshot.hasError) {
                return const Text('Chưa đọc được hồ sơ trên thiết bị.');
              }
              final records = snapshot.data ?? const <ServingReference>[];
              if (records.isEmpty) return const SizedBox.shrink();
              return ExpansionTile(
                title: const Text('Hồ sơ trên thiết bị'),
                subtitle: Text('${records.length} hồ sơ'),
                children: [
                  for (final item in records.reversed)
                    WorkflowCard(
                      title: item.label,
                      onTap: () => openRecord(item.id, reference: item),
                    ),
                ],
              );
            },
          ),
          ExpansionTile(
            title: const Text('Mở hồ sơ bằng mã'),
            children: [
              TextField(
                controller: lookup,
                decoration: const InputDecoration(
                  labelText: 'Mã hồ sơ phục vụ',
                ),
              ),
              TextButton(
                onPressed: () {
                  final id = lookup.text.trim();
                  if (isRecordId(id)) {
                    openRecord(id);
                  } else {
                    workflowNotice(context, 'Nhập mã hồ sơ phục vụ hợp lệ.');
                  }
                },
                child: const Text('Mở hồ sơ'),
              ),
            ],
          ),
        ],
      ),
    ),
  );
}

class _ServingRecordPage extends StatefulWidget {
  const _ServingRecordPage({
    required this.school,
    required this.sync,
    required this.id,
    this.reference,
  });
  final SchoolController school;
  final PhotoSyncController sync;
  final String id;
  final ServingReference? reference;

  @override
  State<_ServingRecordPage> createState() => _ServingRecordPageState();
}

class _ServingRecordPageState extends State<_ServingRecordPage> {
  late Future<SchoolResult> request = load();
  late ServingReference? reference = widget.reference;
  bool busy = false;

  Future<SchoolResult> load() async {
    final result = await widget.school.execute(
      SchoolOperation.servingDetail,
      context: {'id': widget.id},
    );
    final item = result.summary;
    if (!mounted || !isRecordId(item.text('versionId'))) return result;
    final updated = (
      id: widget.id,
      mealDayId: item.text('mealDayId'),
      classId: item.text('classId'),
      label: reference?.label ?? 'Hồ sơ phục vụ',
      versionId: item.text('versionId'),
      version: item.number('version'),
    );
    setState(() => reference = updated);
    try {
      await widget.sync.store.rememberServing(updated);
      unawaited(cacheSampleDishes(updated.versionId));
    } catch (_) {
      if (mounted) {
        workflowNotice(
          context,
          'Đã mở hồ sơ. Không lưu được mã trên thiết bị.',
        );
      }
    }
    return result;
  }

  Future<void> cacheSampleDishes(String versionId) async {
    try {
      if (await widget.sync.store.sampleData(versionId) != null || !mounted) {
        return;
      }
      final menu = await widget.school.execute(
        SchoolOperation.sampleDishes,
        input: {'servingVersionId': versionId},
      );
      if (menu.records.isNotEmpty && mounted && widget.sync.active()) {
        await widget.sync.store.saveSampleData(versionId, {
          'items': [for (final row in menu.records) row.fields],
        });
      }
    } catch (_) {
      // The samples tab retries this read when the device is online.
    }
  }

  Future<void> history() async {
    await openWorkflow<void>(
      context,
      _ServingHistoryPage(widget.school, widget.id),
    );
  }

  Future<void> correct(SchoolRecord detail) async {
    if (busy) return;
    setState(() => busy = true);
    try {
      final day = (await widget.school.execute(
        SchoolOperation.mealDetail,
        context: {'dayId': detail.text('mealDayId')},
      )).summary;
      final date = day.text('date');
      if (DateTime.tryParse(date) == null) {
        throw const SchoolFailure('Chưa tải được ngày của phiên ăn.');
      }
      final settlementResults = await Future.wait([
        widget.school.execute(
          SchoolOperation.portions,
          context: {'dayId': detail.text('mealDayId')},
        ),
        widget.school.execute(
          SchoolOperation.kitchenDiff,
          context: {'id': detail.text('mealDayId')},
        ),
      ]);
      final currentPortion = settlementResults[0].records
          .where((item) => item.text('classId') == detail.text('classId'))
          .firstOrNull;
      final settlementId = currentPortion?.text('settlementId') ?? '';
      final snapshotToken = settlementResults[1].summary.text('snapshotToken');
      if (settlementId.isEmpty || snapshotToken.isEmpty) {
        throw const SchoolFailure(
          'Bản chốt suất đã thay đổi hoặc chưa được áp dụng. Tải lại phiên ăn rồi thử lại.',
        );
      }
      final menus = await widget.school.execute(
        SchoolOperation.menus,
        input: {'from': date, 'to': date},
      );
      final menu = menus.records
          .where((item) => item.text('mealDayId') == detail.text('mealDayId'))
          .firstOrNull;
      final names = <String, String>{};
      if (menu != null) {
        final versions = await widget.school.execute(
          SchoolOperation.menuHistory,
          context: {'id': menu.text('id')},
        );
        for (final version in versions.records) {
          if (version.text('versionId') != detail.text('menuVersionId')) {
            continue;
          }
          for (final dish in version.records('dishes')) {
            names[dish.text('recipeVersionId')] = dish.text('recipeName');
          }
        }
      }
      final label = reference?.label ?? 'Phục vụ · ${shortDate(date)}';
      if (!mounted) return;
      final saved = await openWorkflow<SchoolRecord>(
        context,
        ServingEditor(
          controller: widget.school,
          title: label,
          date: date,
          current: detail,
          settledCount: currentPortion!.number('count'),
          currentSettlementId: settlementId,
          currentSnapshotToken: snapshotToken,
          dishes: [
            for (final (index, dish) in detail.records('dishes').indexed)
              ServingDishDraft(
                names[dish.text('plannedRecipeVersionId')] ??
                    'Món ${index + 1}',
                servingFields(dish),
              ),
            for (final entry in names.entries)
              if (!detail
                  .records('dishes')
                  .any(
                    (dish) => dish.text('plannedRecipeVersionId') == entry.key,
                  ))
                ServingDishDraft(entry.value, {
                  'plannedRecipeVersionId': entry.key,
                  'actualRecipeVersionId': entry.key,
                }),
          ],
        ),
      );
      if (!mounted || saved == null) return;
      final updated = (
        id: widget.id,
        mealDayId: detail.text('mealDayId'),
        classId: detail.text('classId'),
        label: label,
        versionId: saved.text('versionId'),
        version: saved.number('version'),
      );
      var rememberedOnDevice = true;
      try {
        await widget.sync.store.rememberServing(updated);
      } catch (_) {
        rememberedOnDevice = false;
      }
      if (!mounted) return;
      setState(() {
        reference = updated;
        request = load();
      });
      workflowNotice(
        context,
        rememberedOnDevice
            ? 'Đã lưu bản điều chỉnh.'
            : 'Đã lưu bản điều chỉnh. Hãy sao chép mã hồ sơ để mở lại.',
      );
    } catch (error) {
      if (mounted) workflowError(context, error);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Hồ sơ phục vụ'),
      actions: [
        IconButton(
          tooltip: 'Sao chép mã hồ sơ',
          onPressed: () async {
            await Clipboard.setData(ClipboardData(text: widget.id));
            if (context.mounted) {
              workflowNotice(context, 'Đã sao chép mã hồ sơ.');
            }
          },
          icon: const Icon(Icons.copy),
        ),
      ],
    ),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          if (reference case final saved?)
            WorkflowCard(
              title: 'Ảnh minh chứng · Bản ${saved.version}',
              subtitle: saved.label,
              onTap: () => openWorkflow<void>(
                context,
                ServingPhotoPage(sync: widget.sync, serving: saved),
              ),
            ),
          FutureBuilder<SchoolResult>(
            future: request,
            builder: (context, snapshot) => WorkflowResultView(
              snapshot: snapshot,
              onRetry: () => setState(() {
                request = load();
              }),
              builder: (result) {
                final detail = result.summary;
                return Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    MealSectionTitle(
                      'Bản hiện hành ${detail.number('version')}',
                      subtitle: schoolTimestamp(detail.text('recordedAt')),
                    ),
                    if (detail['cookedPortions'] != null)
                      Text(
                        "Đã nấu ${detail.number('cookedPortions')} suất · Phục vụ ${detail.number('mealServedPortions')} suất",
                      ),
                    if (detail.text('varianceReason').isNotEmpty)
                      Text(
                        "Lý do chênh lệch: ${detail.text('varianceReason')}",
                      ),
                    if (detail.flag('hasSourceGap'))
                      const Text('Có nguyên liệu chưa đủ nguồn'),
                    for (final (index, dish)
                        in detail.records('dishes').indexed)
                      ExpansionTile(
                        title: Text(
                          "Món ${index + 1} · ${dish.number('servedPortions')} suất",
                        ),
                        children: [
                          if (dish['dishCookedPortions'] != null)
                            Text(
                              "Đã nấu ${dish.number('dishCookedPortions')} suất cho món này",
                            ),
                          if (dish.text('substitutionReason').isNotEmpty)
                            ListTile(
                              title: const Text('Đổi món'),
                              subtitle: Text(dish.text('substitutionReason')),
                            ),
                          for (final (lineIndex, line)
                              in dish.records('ingredients').indexed)
                            ListTile(
                              title: Text(
                                "${line.text('ingredientName').isEmpty ? 'Nguyên liệu ${lineIndex + 1}' : line.text('ingredientName')} · ${line.text('quantity')} ${line.text('unit')}",
                              ),
                              subtitle: Text(
                                [
                                  for (final (i, allocation)
                                      in line.records('allocations').indexed)
                                    "Nguồn ${i + 1} · ${allocation.text('quantity')} ${allocation.text('unit')}",
                                  if (line.record('sourceGap') case final gap?)
                                    "Thiếu ${gap.text('missingQuantity')} ${gap.text('unit')} · ${gap.text('reason')}",
                                ].join('\n'),
                              ),
                            ),
                        ],
                      ),
                    MealActions(
                      menuLabel: 'Thao tác',
                      actions: [
                        MealAction('Lịch sử', history),
                        MealAction(
                          'Điều chỉnh',
                          busy ? null : () => correct(detail),
                          primary: true,
                        ),
                      ],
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

class _ServingHistoryPage extends StatefulWidget {
  const _ServingHistoryPage(this.school, this.id);
  final SchoolController school;
  final String id;

  @override
  State<_ServingHistoryPage> createState() => _ServingHistoryPageState();
}

class _ServingHistoryPageState extends State<_ServingHistoryPage> {
  late Future<SchoolResult> request = load();

  Future<SchoolResult> load() => widget.school.execute(
    SchoolOperation.servingHistory,
    context: {'id': widget.id},
  );

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Lịch sử phục vụ')),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          FutureBuilder<SchoolResult>(
            future: request,
            builder: (context, snapshot) => WorkflowResultView(
              snapshot: snapshot,
              onRetry: () => setState(() {
                request = load();
              }),
              builder: (result) => Column(
                children: [
                  if (result.records.isEmpty)
                    const MealEmpty('Chưa có lịch sử.'),
                  for (final version in result.records.reversed)
                    WorkflowCard(
                      title: 'Bản ${version.number('version')}',
                      subtitle: [
                        schoolTimestamp(version.text('recordedAt')),
                        version.text('reason'),
                      ].where((value) => value.isNotEmpty).join(' · '),
                    ),
                ],
              ),
            ),
          ),
        ],
      ),
    ),
  );
}
