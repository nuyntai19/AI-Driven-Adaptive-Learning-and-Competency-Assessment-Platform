import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import { createRequire } from "node:module";
import ts from "typescript";
import React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import * as previewUtils from "../src/components/math/mathPreviewUtils.ts";
import * as mathExpression from "../src/utils/mathExpression.ts";
import * as mathDelimiters from "../src/utils/mathDelimiters.ts";

const require = createRequire(import.meta.url);
function component(relative: string, dependencies: Record<string, unknown> = {}) {
  const code = ts.transpileModule(fs.readFileSync(new URL(`../src/components/${relative}.tsx`, import.meta.url), "utf8"),
    { compilerOptions: { module: ts.ModuleKind.CommonJS, jsx: ts.JsxEmit.ReactJSX, esModuleInterop: true, target: ts.ScriptTarget.ES2020 } }).outputText;
  const exports: Record<string, any> = {};
  vm.runInNewContext(code, { exports, require: (name: string) => dependencies[name] ?? require(name) });
  return exports;
}
const rich = component("math/RichMathText", { "../../utils/mathExpression": mathExpression, "../../utils/mathDelimiters.ts": mathDelimiters });
const preview = component("math/MathPreviewCore", { "./mathPreviewUtils": previewUtils, "./RichMathText": rich });
const rubric = component("reviews/RubricGradeView", { "../math/RichMathText": rich });

test("legacy tutor feedback renders bare set notation alongside delimited math without repairing the answer", () => {
  for (const text of [
    String.raw`Em viết D\setminus\mathbb{R}\{2\} thay vì \mathbb{R}\setminus\{2\}.`,
    String.raw`Em viết D\setminus\mathbb{R}\left\{2\right\} thay vì $D=\mathbb{R}\setminus\{2\}$.`,
    String.raw`Em viết D\setminus\mathbb{R}\{2\}, loại điểm $x=2$.`,
    String.raw`Điều kiện x - 2 \neq 0 nên x \neq 2.`,
    String.raw`Tập hợp \mathbb{R}\setminus\{\frac{1}{2}\} là kết quả.`,
    String.raw`Kết quả D = \mathbb{R}\setminus\{2\}.`,
  ]) {
    const html = renderToStaticMarkup(React.createElement(rich.RichMathText, { text }));
    assert.match(html, /class="katex"/);
    assert.doesNotMatch(html, /katex-error/);
    const visible = html.replace(/<annotation[\s\S]*?<\/annotation>/g, "");
    assert.doesNotMatch(visible, /\\(?:mathbb|setminus|neq|frac)/);
    if (text.includes("D\\setminus")) {
      assert.match(html, /D\\setminus\\mathbb/);
      const sourceMath = mathExpression.tokenizePlainText(text.split(" thay vì ")[0]).filter(p => p.type === "math");
      assert.ok(sourceMath.some(p => p.latex?.startsWith(String.raw`D\setminus\mathbb`)));
    }
  }
});

test("whole formula delimiters are removed for the KaTeX formula API, not mixed content", () => {
  for (const formula of ["$ \\text{10} $", "$$ \\text{10} $$", "\\( \\text{10} \\)", "\\[ \\text{10} \\]", "\\text{10}"]) {
    assert.equal(previewUtils.unwrapMathDelimiters(formula), "\\text{10}");
    assert.doesNotMatch(previewUtils.renderSafeKatex(formula)!, /katex-error/);
  }
  assert.equal(previewUtils.unwrapMathDelimiters("$x$ + $y$"), "$x$ + $y$");
  assert.equal(previewUtils.unwrapMathDelimiters("Giá $10"), "Giá $10");
  assert.equal(previewUtils.renderSafeKatex("$ $"), null);
});

test("actual readonly preview renders the saved numeric answer instead of red dollar notation", () => {
  const html = renderToStaticMarkup(React.createElement(preview.MathPreviewCore, { formula: "$ \\text{10} $", mode: "formula" }));
  assert.match(html, /class="katex"/);
  assert.doesNotMatch(html, /katex-error/);
});

test("the shared rubric renders inline math in titles and AI comments without changing scores", () => {
  const html = renderToStaticMarkup(React.createElement(rubric.RubricGradeView, { grade: { maxScore: 10, awardedScore: 10,
    criteria: [{ criterionId: "method", title: "Góc $60^{\\circ}$", maxScore: 4, awardedScore: 4,
      comment: "Tính đúng $BC^2 = 52$." }, { criterionId: "result", title: "Kết quả", maxScore: 6, awardedScore: 6 }] } }));
  assert.equal((html.match(/class="katex"/g) ?? []).length, 2);
  assert.doesNotMatch(html, /katex-error/);
  assert.match(html, /4 \/ 4/);
  assert.match(html, /Tổng: 10 \/ 10/);
  assert.doesNotMatch(html, /<input|<textarea|<button/);
});

test("math remains untrusted: HTML commands do not create executable markup", () => {
  const html = previewUtils.renderSafeKatex("$\\href{javascript:alert(1)}{x}$")!;
  assert.doesNotMatch(html, /href="javascript:/);
});

test("actual rich renderer keeps escaped dollars inside formulas and literal dollars in prose", () => {
  const html = renderToStaticMarkup(React.createElement(rich.RichMathText, {
    text: String.raw`Chi phí \$5; tính $\text{Giá \$5}+x$ và $y+1$.`,
  }));
  assert.equal((html.match(/class="katex"/g) ?? []).length, 2);
  assert.match(html, /Chi phí \$5; tính /);
  assert.doesNotMatch(html, /katex-error|\\\$5; tính/);
  const literal = renderToStaticMarkup(React.createElement(rich.RichMathText, { text: String.raw`\$5` }));
  assert.match(literal, />\$5</);
  assert.doesNotMatch(literal, /katex|\\\$/);
});

test("all renderer delimiters remain supported with escaped dollars and multiple display blocks", () => {
  const html = renderToStaticMarkup(React.createElement(rich.RichMathText, {
    text: String.raw`$\text{\$5}$; $$\text{\$5}$$; \(\text{\$5}\); \[\text{\$5}\]`,
  }));
  assert.equal((html.match(/class="katex"/g) ?? []).length, 4);
  assert.equal((html.match(/class="katex-display"/g) ?? []).length, 2);
  assert.doesNotMatch(html, /katex-error/);
  const blocks = renderToStaticMarkup(React.createElement(rich.RichMathText, { text: "$$x$$ và $$y$$" }));
  assert.equal((blocks.match(/class="katex"/g) ?? []).length, 2);
  assert.doesNotMatch(blocks, /katex-error/);
});
