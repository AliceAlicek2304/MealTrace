import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../domain/kitchen_commands.dart';
import '../domain/school_models.dart';
import 'school_controller.dart';
import 'school_widgets.dart';
import 'kitchen_editor_page.dart';
import '../../../core/presentation/meal_widgets.dart';

class RecipePage extends StatefulWidget {
  const RecipePage({
    super.key,
    required this.repository,
    required this.roles,
    required this.onUnauthorized,
  });
  final SchoolRepository repository;
  final List<String> roles;
  final Future<void> Function() onUnauthorized;
  @override
  State<RecipePage> createState() => _RecipePageState();
}

class _RecipePageState extends State<RecipePage> {
  final id = TextEditingController(),
      version = TextEditingController(text: '1'),
      recipeSearch = TextEditingController();
  final key = GlobalKey<FormState>();
  late final SchoolController controller;
  SchoolRecord? result;
  String? error;
  bool busy = false;
  DateTime? validAt, knownAt;
  String? loadedId;
  int? loadedVersion;
  String calculationMode = 'recompute';
  List<SchoolRecord> recipes = const [];
  String? catalogError;
  bool catalogLoading = false;
  int catalogPage = 1, catalogTotal = 0, catalogGeneration = 0;
  static const catalogPageSize = 25;
  Timer? searchDebounce;
  @override
  void initState() {
    super.initState();
    controller = SchoolController(
      widget.repository,
      widget.roles,
      widget.onUnauthorized,
    );
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) loadRecipes();
    });
  }

  @override
  void dispose() {
    id.dispose();
    version.dispose();
    recipeSearch.dispose();
    searchDebounce?.cancel();
    controller.dispose();
    super.dispose();
  }

  void clearResult() => setState(() {
    result = null;
    loadedId = null;
    loadedVersion = null;
    error = null;
  });

  Future<void> loadRecipes({int? page}) async {
    final requestedPage = page ?? catalogPage;
    final generation = ++catalogGeneration;
    setState(() {
      catalogLoading = true;
      catalogError = null;
      catalogPage = requestedPage;
    });
    try {
      final response = await controller.execute(
        SchoolOperation.recipeCatalog,
        input: {
          'search': recipeSearch.text.trim(),
          'page': requestedPage,
          'pageSize': catalogPageSize,
        },
      );
      if (!mounted || generation != catalogGeneration) return;
      setState(() {
        recipes = response.records;
        catalogTotal = response.total;
      });
    } on SchoolFailure catch (failure) {
      if (mounted && generation == catalogGeneration) {
        setState(() => catalogError = failure.message);
      }
    } catch (_) {
      if (mounted && generation == catalogGeneration) {
        setState(() => catalogError = 'Không tải được danh sách công thức.');
      }
    } finally {
      if (mounted && generation == catalogGeneration) {
        setState(() => catalogLoading = false);
      }
    }
  }

  void searchRecipes(String _) {
    searchDebounce?.cancel();
    ++catalogGeneration;
    setState(() {
      catalogPage = 1;
      catalogLoading = true;
      catalogError = null;
    });
    searchDebounce = Timer(const Duration(milliseconds: 350), () {
      if (mounted) loadRecipes(page: 1);
    });
  }

  void selectRecipe(SchoolRecord recipe) {
    FocusScope.of(context).unfocus();
    setState(() {
      id.text = recipe.text('recipeId');
      version.text = recipe.text('version').isEmpty
          ? '1'
          : recipe.text('version');
      result = null;
      loadedId = null;
      loadedVersion = null;
      error = null;
    });
  }

  Future<void> lookup() async {
    if (busy || !key.currentState!.validate()) return;
    setState(() {
      busy = true;
      error = null;
      result = null;
      loadedId = null;
      loadedVersion = null;
    });
    final requestedId = id.text.trim(),
        requestedVersion = int.parse(version.text.trim());
    try {
      final response = await controller.execute(
        SchoolOperation.nutrition,
        context: {'id': requestedId, 'v': requestedVersion},
        input: {
          'mode': calculationMode,
          if (calculationMode != 'pinned' && validAt != null)
            'validAt': validAt!.toIso8601String(),
          if (calculationMode != 'pinned' && knownAt != null)
            'knownAt': knownAt!.toIso8601String(),
        },
      );
      if (mounted) {
        setState(() {
          result = response.summary;
          loadedId = requestedId;
          loadedVersion = requestedVersion;
        });
      }
    } on SchoolFailure catch (failure) {
      if (mounted) setState(() => error = failure.message);
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  Future<void> edit(bool create) async {
    final saved = await Navigator.push<SchoolRecord>(
      context,
      MaterialPageRoute(
        builder: (_) => KitchenEditorPage(
          operation: create
              ? SchoolOperation.createRecipe
              : SchoolOperation.recipeVersion,
          repository: widget.repository,
          roles: widget.roles,
          onUnauthorized: widget.onUnauthorized,
          record: create ? null : SchoolRecord({'id': loadedId}),
          expectedVersion: create ? null : loadedVersion,
        ),
      ),
    );
    if (!mounted || saved == null) return;
    setState(() {
      id.text = saved.text('recipeId');
      version.text = saved.text('version');
      validAt = null;
      knownAt = null;
    });
    ScaffoldMessenger.of(
      context,
    ).showSnackBar(const SnackBar(content: Text('Đã lưu công thức.')));
    await loadRecipes(page: 1);
    await lookup();
  }

  Future<void> chooseTime(bool known) async {
    final now = DateTime.now().toUtc().add(const Duration(hours: 7));
    final date = await showDatePicker(
      context: context,
      initialDate: now,
      firstDate: DateTime(2000),
      lastDate: DateTime(2100),
    );
    if (!mounted || date == null) return;
    final time = await showTimePicker(
      context: context,
      initialTime: TimeOfDay(hour: now.hour, minute: now.minute),
    );
    if (!mounted || time == null) return;
    clearResult();
    setState(() {
      final value = DateTime.utc(
        date.year,
        date.month,
        date.day,
        time.hour,
        time.minute,
      ).subtract(const Duration(hours: 7));
      if (known) {
        knownAt = value;
      } else {
        validAt = value;
      }
    });
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Công thức & dinh dưỡng')),
    body: SafeArea(
      child: Form(
        key: key,
        child: ListView(
          padding: const EdgeInsets.fromLTRB(16, 16, 16, 100),
          children: [
            OutlinedButton.icon(
              onPressed: busy ? null : () => edit(true),
              icon: const Icon(Icons.add),
              label: const Text('Tạo công thức'),
            ),
            const SizedBox(height: 24),
            const MealSectionTitle(
              'Danh sách công thức',
              subtitle: 'Tìm theo tên hoặc mã rồi chọn để tra cứu',
            ),
            TextField(
              controller: recipeSearch,
              onChanged: searchRecipes,
              decoration: InputDecoration(
                labelText: 'Tìm theo tên hoặc mã công thức',
                prefixIcon: const Icon(Icons.search),
                suffixIcon: recipeSearch.text.isEmpty
                    ? null
                    : IconButton(
                        tooltip: 'Xóa tìm kiếm',
                        onPressed: () {
                          recipeSearch.clear();
                          searchRecipes('');
                        },
                        icon: const Icon(Icons.clear),
                      ),
              ),
            ),
            if (catalogLoading) ...[
              const SizedBox(height: 8),
              const LinearProgressIndicator(),
            ],
            if (catalogError != null) ...[
              const SizedBox(height: 8),
              Text(
                catalogError!,
                style: TextStyle(color: Theme.of(context).colorScheme.error),
              ),
              TextButton.icon(
                onPressed: catalogLoading ? null : () => loadRecipes(),
                icon: const Icon(Icons.refresh),
                label: const Text('Tải lại danh sách'),
              ),
            ] else if (recipes.isEmpty && !catalogLoading) ...[
              const Padding(
                padding: EdgeInsets.symmetric(vertical: 12),
                child: Text('Chưa có công thức phù hợp.'),
              ),
            ] else ...[
              const SizedBox(height: 8),
              ...recipes.map(
                (recipe) => Card(
                  child: ListTile(
                    title: Text(
                      recipe.text('name').isEmpty
                          ? 'Công thức chưa có tên'
                          : recipe.text('name'),
                    ),
                    subtitle: Text(
                      'Mã: ${recipe.text('recipeId')}  ·  Phiên bản '
                      '${recipe.text('version').isEmpty ? '1' : recipe.text('version')}',
                    ),
                    trailing: TextButton(
                      onPressed: busy ? null : () => selectRecipe(recipe),
                      child: const Text('Chọn'),
                    ),
                  ),
                ),
              ),
              if (catalogTotal > catalogPageSize) ...[
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    TextButton.icon(
                      onPressed: catalogLoading || catalogPage <= 1
                          ? null
                          : () => loadRecipes(page: catalogPage - 1),
                      icon: const Icon(Icons.chevron_left),
                      label: const Text('Trước'),
                    ),
                    Text(
                      'Trang $catalogPage / ${(catalogTotal / catalogPageSize).ceil()}',
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                    TextButton.icon(
                      onPressed:
                          catalogLoading ||
                              catalogPage * catalogPageSize >= catalogTotal
                          ? null
                          : () => loadRecipes(page: catalogPage + 1),
                      icon: const Icon(Icons.chevron_right),
                      label: const Text('Sau'),
                    ),
                  ],
                ),
              ],
            ],
            const SizedBox(height: 12),
            const MealSectionTitle(
              'Định lượng & dinh dưỡng',
              subtitle: 'Đối chiếu dữ liệu theo phiên bản công thức',
            ),
            TextFormField(
              controller: id,
              enabled: !busy,
              onChanged: (_) => clearResult(),
              decoration: const InputDecoration(labelText: 'Mã công thức'),
              validator: (value) => isRecordId(value?.trim() ?? '')
                  ? null
                  : 'Nhập mã công thức hợp lệ.',
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: version,
              enabled: !busy,
              onChanged: (_) => clearResult(),
              keyboardType: TextInputType.number,
              decoration: const InputDecoration(labelText: 'Phiên bản'),
              validator: (value) {
                final n = int.tryParse(value?.trim() ?? '');
                return n != null && n > 0 && n <= 2147483647
                    ? null
                    : 'Nhập phiên bản nguyên dương.';
              },
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<String>(
              isExpanded: true,
              initialValue: calculationMode,
              decoration: const InputDecoration(labelText: 'Dữ liệu tính'),
              items: const [
                DropdownMenuItem(
                  value: 'recompute',
                  child: Text(
                    'Tính theo dữ liệu hiện hành',
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
                DropdownMenuItem(
                  value: 'pinned',
                  child: Text(
                    'Theo phiên bản đã lưu',
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
              ],
              onChanged: busy
                  ? null
                  : (value) {
                      if (value == null) return;
                      setState(() {
                        calculationMode = value;
                        result = null;
                        loadedId = null;
                        loadedVersion = null;
                        error = null;
                      });
                    },
            ),
            if (calculationMode == 'recompute')
              ExpansionTile(
                title: const Text('Thời điểm đối chiếu'),
                children: [
                  ListTile(
                    title: const Text('Áp dụng tại (UTC+7)'),
                    subtitle: Text(
                      validAt == null
                          ? 'Hiện tại'
                          : displayValue(validAt!.toIso8601String()),
                    ),
                    onTap: busy ? null : () => chooseTime(false),
                  ),
                  ListTile(
                    title: const Text('Thông tin đã ghi nhận đến (UTC+7)'),
                    subtitle: Text(
                      knownAt == null
                          ? 'Hiện tại'
                          : displayValue(knownAt!.toIso8601String()),
                    ),
                    onTap: busy ? null : () => chooseTime(true),
                  ),
                  TextButton(
                    onPressed: busy
                        ? null
                        : () {
                            clearResult();
                            setState(() {
                              validAt = null;
                              knownAt = null;
                            });
                          },
                    child: const Text('Dùng thời điểm hiện tại'),
                  ),
                ],
              ),
            FilledButton(
              onPressed: busy ? null : lookup,
              child: Text(busy ? 'Đang tra cứu…' : 'Xem dinh dưỡng'),
            ),
            if (error != null) ...[
              const SizedBox(height: 12),
              Text(error!),
              TextButton(
                onPressed: busy ? null : lookup,
                child: const Text('Thử lại'),
              ),
            ],
            if (result case final data?) ...[
              const SizedBox(height: 20),
              _RecipeNutritionResults(
                data: data,
                fallbackVersion: loadedVersion,
                selectedMode: calculationMode,
              ),
              TextButton.icon(
                onPressed: () async {
                  await Clipboard.setData(ClipboardData(text: loadedId!));
                  if (context.mounted) {
                    ScaffoldMessenger.of(context).showSnackBar(
                      const SnackBar(
                        content: Text('Đã sao chép mã công thức.'),
                      ),
                    );
                  }
                },
                icon: const Icon(Icons.copy),
                label: const Text('Sao chép mã công thức'),
              ),
              OutlinedButton(
                onPressed: busy ? null : () => edit(false),
                child: const Text('Thêm bản công thức'),
              ),
            ],
          ],
        ),
      ),
    ),
  );
}

const _nutritionMetrics = [
  (key: 'kcal', label: 'Năng lượng', unit: 'kcal'),
  (key: 'proteinG', label: 'Đạm', unit: 'g'),
  (key: 'fatG', label: 'Béo', unit: 'g'),
  (key: 'carbG', label: 'Carbohydrate', unit: 'g'),
];

String _nutritionNumber(Object? value) {
  if (value is! num) return 'Chưa đủ dữ liệu';
  return value
      .toStringAsFixed(2)
      .replaceFirst(RegExp(r'\.?0+$'), '')
      .replaceAll('.', ',');
}

String _signedNutritionNumber(Object? value) {
  if (value is! num) return 'Chưa đủ dữ liệu';
  if (value > 0) return '+${_nutritionNumber(value)}';
  if (value < 0) return '−${_nutritionNumber(value.abs())}';
  return _nutritionNumber(value);
}

class _RecipeNutritionResults extends StatelessWidget {
  const _RecipeNutritionResults({
    required this.data,
    required this.fallbackVersion,
    required this.selectedMode,
  });

  final SchoolRecord data;
  final int? fallbackVersion;
  final String selectedMode;

  @override
  Widget build(BuildContext context) {
    final inputs = data.record('inputs');
    final lines = data.records('lines');
    final mode = data.text('mode').isEmpty ? selectedMode : data.text('mode');
    final modeLabel = mode == 'pinned'
        ? 'Theo phiên bản đã lưu'
        : 'Theo dữ liệu hiện hành';
    final version = inputs?.text('recipeVersion') ?? '';
    final servingBasis = inputs?.text('servingBasis') ?? '';
    final incomplete = data.records('incompleteData');
    final unverified = data.records('unverifiedConversions');
    final pinned = data.record('pinnedPerServing');
    final delta = data.record('deltaFromPinned');

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        MealSectionTitle(
          'Dinh dưỡng mỗi suất',
          subtitle:
              'Phiên bản ${version.isEmpty ? fallbackVersion ?? '—' : version}'
              '${servingBasis.isEmpty ? '' : ' · $servingBasis suất'}',
        ),
        MealStatus(modeLabel, positive: mode == 'pinned'),
        const SizedBox(height: 10),
        _NutritionMetricGrid(values: data.record('perServing')),
        if (mode != 'pinned' && pinned != null && delta != null) ...[
          const SizedBox(height: 16),
          Card(
            color: Theme.of(context).colorScheme.secondaryContainer,
            child: Padding(
              padding: const EdgeInsets.all(14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    'So với phiên bản đã lưu',
                    style: Theme.of(context).textTheme.titleSmall,
                  ),
                  const SizedBox(height: 4),
                  const Text('Chênh lệch dinh dưỡng mỗi suất'),
                  const SizedBox(height: 10),
                  _NutritionMetricGrid(values: delta, signed: true),
                ],
              ),
            ),
          ),
        ],
        if (incomplete.isNotEmpty || unverified.isNotEmpty) ...[
          const SizedBox(height: 12),
          Card(
            color: Theme.of(context).colorScheme.errorContainer,
            child: Padding(
              padding: const EdgeInsets.all(14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    'Có dữ liệu cần kiểm tra',
                    style: Theme.of(context).textTheme.titleSmall,
                  ),
                  for (final item in incomplete)
                    Padding(
                      padding: const EdgeInsets.only(top: 6),
                      child: Text(
                        '${item.text('ingredientName')}: thiếu '
                        '${item.values('missingFields').map(_missingNutrientLabel).join(', ')}.',
                      ),
                    ),
                  if (unverified.isNotEmpty)
                    Padding(
                      padding: const EdgeInsets.only(top: 6),
                      child: Text(
                        'Chưa xác minh được quy đổi ml sang g cho: '
                        '${unverified.map((item) => item.text('name')).join(', ')}.',
                      ),
                    ),
                ],
              ),
            ),
          ),
        ],
        const SizedBox(height: 12),
        Card(
          child: ExpansionTile(
            title: Text('Chi tiết thành phần (${lines.length})'),
            children: [
              if (lines.isEmpty)
                const Padding(
                  padding: EdgeInsets.all(16),
                  child: Text('Phiên bản này chưa có thành phần.'),
                ),
              for (final line in lines) _NutritionLineDetails(line: line),
            ],
          ),
        ),
        Card(
          child: ExpansionTile(
            title: const Text('Mốc dữ liệu và phiên bản'),
            children: [
              if (version.isNotEmpty)
                _nutritionInfo('Phiên bản công thức', version),
              if (servingBasis.isNotEmpty)
                _nutritionInfo('Số suất của công thức', servingBasis),
              if (inputs != null &&
                  inputs.text('recipeVersionRecordedAt').isNotEmpty)
                _nutritionInfo(
                  'Phiên bản được ghi nhận',
                  displayValue(inputs['recipeVersionRecordedAt']),
                ),
              if (inputs?['validAt'] != null)
                _nutritionInfo(
                  'Dữ liệu có hiệu lực tại',
                  displayValue(inputs?['validAt']),
                ),
              if (inputs?['knownAt'] != null)
                _nutritionInfo(
                  'Dữ liệu được ghi nhận đến',
                  displayValue(inputs?['knownAt']),
                ),
              if (inputs == null)
                const Padding(
                  padding: EdgeInsets.all(16),
                  child: Text('Không có thông tin mốc dữ liệu.'),
                ),
            ],
          ),
        ),
      ],
    );
  }
}

class _NutritionMetricGrid extends StatelessWidget {
  const _NutritionMetricGrid({required this.values, this.signed = false});
  final SchoolRecord? values;
  final bool signed;

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, constraints) {
      const spacing = 8.0;
      final columns = constraints.maxWidth >= 640 ? 4 : 2;
      final width = (constraints.maxWidth - spacing * (columns - 1)) / columns;
      return Wrap(
        spacing: spacing,
        runSpacing: spacing,
        children: [
          for (final metric in _nutritionMetrics)
            SizedBox(
              width: width,
              child: Card(
                margin: EdgeInsets.zero,
                child: Padding(
                  padding: const EdgeInsets.all(12),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(metric.label),
                      const SizedBox(height: 5),
                      Text(
                        signed
                            ? _signedNutritionNumber(values?[metric.key])
                            : _nutritionNumber(values?[metric.key]),
                        style: Theme.of(context).textTheme.titleMedium,
                      ),
                      Text(metric.unit),
                    ],
                  ),
                ),
              ),
            ),
        ],
      );
    },
  );
}

class _NutritionLineDetails extends StatelessWidget {
  const _NutritionLineDetails({required this.line});
  final SchoolRecord line;

  @override
  Widget build(BuildContext context) {
    final input = line.record('input');
    final conversion = line.record('conversion');
    final contribution = line.record('contribution');
    final quantity = input?['quantity'];
    final basis = input?.text('weightBasis') ?? '';

    return Card(
      margin: const EdgeInsets.fromLTRB(12, 0, 12, 10),
      child: ExpansionTile(
        leading: line.flag('changedFromPinned')
            ? const Icon(Icons.sync, semanticLabel: 'Dữ liệu đã cập nhật')
            : null,
        title: Text(line.text('ingredientName')),
        subtitle: Text(
          quantity == null
              ? '${_nutritionNumber(line['gramsPerPortion'])} g mỗi suất'
              : '${_nutritionNumber(quantity)} ${input!.text('unit')} '
                    'cho ${input.text('servingBasis')} suất',
        ),
        children: [
          if (line.flag('changedFromPinned'))
            const Padding(
              padding: EdgeInsets.fromLTRB(16, 0, 16, 8),
              child: MealStatus('Dữ liệu đã cập nhật'),
            ),
          const ListTile(
            dense: true,
            title: Text('Đóng góp dinh dưỡng mỗi suất'),
          ),
          for (final metric in _nutritionMetrics)
            ListTile(
              dense: true,
              title: Text(metric.label),
              trailing: Text(
                '${_nutritionNumber(contribution?[metric.key])} ${metric.unit}',
              ),
            ),
          _nutritionInfo(
            'Lượng quy đổi mỗi suất',
            '${_nutritionNumber(line['gramsPerPortion'])} g',
          ),
          if (basis.isNotEmpty)
            _nutritionInfo(
              'Cách tính lượng',
              basis == 'edible' ? 'Phần ăn được' : 'Nguyên liệu chưa sơ chế',
            ),
          if (line.text('source').isNotEmpty)
            _nutritionInfo('Nguồn dinh dưỡng', line.text('source')),
          if (line.text('sourceRef').isNotEmpty)
            _nutritionInfo('Tài liệu tham chiếu', line.text('sourceRef')),
          if (conversion?['gramsPerMl'] != null)
            _nutritionInfo(
              'Mật độ quy đổi',
              '${_nutritionNumber(conversion!['gramsPerMl'])} g/ml',
            ),
        ],
      ),
    );
  }
}

Widget _nutritionInfo(String label, String value) =>
    ListTile(dense: true, title: Text(label), subtitle: Text(value));

String _missingNutrientLabel(Object? field) => switch (field?.toString()) {
  'energyKcal' => 'năng lượng',
  'proteinG' => 'đạm',
  'fatG' => 'béo',
  'carbG' => 'carbohydrate',
  null => 'chỉ số chưa có dữ liệu',
  _ => field.toString(),
};
