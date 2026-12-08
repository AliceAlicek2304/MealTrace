const mealLabels: Readonly<Record<string, string>> = {
  breakfast: 'Bữa sáng',
  lunch: 'Bữa trưa',
  snack: 'Bữa phụ',
  afternoonsnack: 'Bữa phụ',
  'bữasáng': 'Bữa sáng',
  'bữatrưa': 'Bữa trưa',
  'bữaphụ': 'Bữa phụ',
  'bữaxế': 'Bữa phụ',
}

const mealTypes: Readonly<Record<string, string>> = {
  breakfast: 'Breakfast',
  lunch: 'Lunch',
  snack: 'Snack',
  'bữasáng': 'Breakfast',
  'bữatrưa': 'Lunch',
  'bữaphụ': 'Snack',
  'bữaxế': 'Snack',
}

function mealTypeKey(value: string) {
  return value.trim().toLocaleLowerCase('vi-VN').replace(/[\s_-]+/g, '')
}

export function mealTypeLabel(value: string) {
  return mealLabels[mealTypeKey(value)] ?? value
}

export function canonicalMealType(value: string): string | null {
  return mealTypes[mealTypeKey(value)] ?? null
}
