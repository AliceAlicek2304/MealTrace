import 'school_models.dart';

typedef ServingFields = Map<String, Object?>;

int? portionInput(String text, {bool allowZero = false}) {
  final count = int.tryParse(text.trim(), radix: 10);
  if (count == null || count < (allowZero ? 0 : 1) || count > 2147483647) {
    return null;
  }
  return count;
}

bool sameServingInput(Object? left, Object? right) {
  if (left is Map && right is Map) {
    return left.length == right.length &&
        left.keys.every(
          (key) =>
              right.containsKey(key) && sameServingInput(left[key], right[key]),
        );
  }
  if (left is List && right is List) {
    return left.length == right.length &&
        left.indexed.every((item) => sameServingInput(item.$2, right[item.$1]));
  }
  return left == right;
}

String servingUnitGroup(String unit) => switch (unit.toLowerCase()) {
  'g' || 'kg' => 'g',
  'ml' || 'l' => 'ml',
  _ => '',
};

double? servingQuantity(String value) {
  final normalized = value.trim().replaceAll(',', '.');
  if (!RegExp(r'^\d{1,9}(\.\d{1,6})?$').hasMatch(normalized)) return null;
  final quantity = double.parse(normalized);
  return quantity > 0 ? quantity : null;
}

ServingFields servingFields(SchoolRecord record) {
  Object? thaw(Object? value) => switch (value) {
    SchoolRecord() => servingFields(value),
    List<Object?>() => value.map(thaw).toList(),
    _ => value,
  };
  return record.fields.map((key, value) => MapEntry(key, thaw(value)));
}

class ServingDishDraft {
  const ServingDishDraft(this.label, this.fields);
  final String label;
  final ServingFields fields;
}

ServingFields dishPayload(SchoolRecord dish, {bool cooking = false}) => {
  'plannedRecipeVersionId': dish.text('plannedRecipeVersionId'),
  'actualRecipeVersionId': dish.text('actualRecipeVersionId'),
  if (!cooking) 'servedPortions': dish.number('servedPortions'),
  if (dish['dishCookedPortions'] != null)
    'dishCookedPortions': dish.number('dishCookedPortions'),
  'substitutionReason': dish.text('substitutionReason').isEmpty
      ? null
      : dish.text('substitutionReason'),
  'ingredients': [
    for (final item in dish.records('ingredients'))
      {
        ...servingFields(item)..remove('ingredientName'),
        'allocations': [
          for (final allocation in item.records('allocations'))
            servingFields(allocation)..remove('sourceLabel'),
        ],
      },
  ],
};
