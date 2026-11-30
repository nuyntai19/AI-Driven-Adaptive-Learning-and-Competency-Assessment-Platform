import test from "node:test";
import assert from "node:assert/strict";
import { paginationItems } from "../src/utils/pagination.ts";

test("page six of seven remains visible", () => {
  assert.deepEqual(paginationItems(6, 7), [1, 2, 3, 4, 5, 6, 7]);
  assert.deepEqual(paginationItems(1, 0), []);
});

test("large banks retain both ends and the current page and its neighbours", () => {
  for (let total = 1; total <= 100; total++) for (let page = 1; page <= total; page++) {
    const items = paginationItems(page, total);
    assert.ok(items.length <= 7);
    assert.equal(new Set(items).size, items.length);
    for (const n of [1, total, page - 1, page, page + 1]) {
      if (n >= 1 && n <= total) assert.ok(items.includes(n));
    }
  }
});
