export function paginationItems(page: number, total: number): (number | "left" | "right")[] {
  if (total <= 7) return Array.from({ length: total }, (_, i) => i + 1);
  if (page <= 4) return [1, 2, 3, 4, 5, "right", total];
  if (page >= total - 3) return [1, "left", total - 4, total - 3, total - 2, total - 1, total];
  return [1, "left", page - 1, page, page + 1, "right", total];
}
