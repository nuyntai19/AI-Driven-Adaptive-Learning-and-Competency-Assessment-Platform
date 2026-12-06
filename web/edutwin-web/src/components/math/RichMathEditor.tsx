import React, { useState, useRef, useEffect, useCallback, forwardRef, useImperativeHandle } from "react";
import katex from "katex";
import {
  cleanFormulaForInsertion,
  validateAndCleanFormula,
  validateTextMathFormulas,
} from "../../pages/centerManagerQuestionEditorHelpers";
import { VisualMathField } from "./VisualMathField";
import {
  serializeEditorDom,
  createMathSpan,
  hydrateEditorDom,
  resolveRichMathPopoverTheme,
} from "./richMathEditorHelpers";
import { useThemeMode } from "../../utils/themeMode";
import {
  hideVirtualKeyboard,
  isVirtualKeyboardVisible,
  isVirtualKeyboardDismissalActive,
  consumeVirtualKeyboardDismissalProtection,
  clearVirtualKeyboardDismissalProtection,
} from "../../utils/visualMathFieldLifecycle";

export interface RichMathEditorProps {
  value: string;
  onChange: (nextValue: string) => void;
  placeholder?: string;
  disabled?: boolean;
  minHeight?: string;
  singleLine?: boolean;
  label?: string;
  className?: string;
  id?: string;
  variant?: "center-manager" | "teacher" | "student" | "neutral";
  onFocus?: () => void;
}

export interface RichMathEditorRef {
  insertLatex: (latex: string) => void;
  insertText: (text: string) => void;
  focus: () => void;
  clear: () => void;
}

/**
 * RichMathEditor: WYSIWYG mixed-content editor for Vietnamese prose + interactive inline math formulas.
 *
 * Core Capabilities:
 * - Direct Vietnamese prose input (native IME, copy/paste, text selection).
 * - Inline math nodes rendered via KaTeX directly in the text flow (no raw LaTeX visible).
 * - Typing "$" or pressing Ctrl+M seamlessly spawns an anchored in-place MathLive popover at the caret.
 * - Placeholder safety: blocks committing/saving when \placeholder{} remains unfilled.
 * - In-place editing: clicking any rendered formula opens an anchored popover for modification.
 * - Enter commits formula; Escape or click-outside cancels.
 * - Clean whitespace management (no stray NBSP).
 * - Under-the-hood serialization to canonical "prose + $latex$" for API contracts.
 */
export const RichMathEditor = forwardRef<RichMathEditorRef, RichMathEditorProps>(
  (
    {
      value,
      onChange,
      placeholder = "Nhập văn bản... (Gõ $ hoặc Ctrl+M để chèn công thức toán)",
      disabled = false,
      minHeight = "96px",
      singleLine = false,
      label,
      className = "",
      id,
      variant = "center-manager",
      onFocus,
    },
    ref
  ) => {
  const { isDark } = useThemeMode();
  const [viewMode, setViewMode] = useState<"visual" | "source">("visual");
  const [copyStatus, setCopyStatus] = useState<"idle" | "copied" | "error">("idle");
  const [activeMathNode, setActiveMathNode] = useState<{
    element: HTMLElement;
    latex: string;
    isNew?: boolean;
  } | null>(null);

  const [dialogLatex, setDialogLatex] = useState<string>("");
  const [dialogError, setDialogError] = useState<string | null>(null);
  const [popoverPos, setPopoverPos] = useState<{ top: number; left: number; maxHeight: number } | null>(null);

  const editorRef = useRef<HTMLDivElement>(null);
  const popoverRef = useRef<HTMLDivElement>(null);
  // Native math-node listeners can outlive a render; consult the current lock.
  const disabledRef = useRef(disabled);
  disabledRef.current = disabled;
  const isLocalChangeRef = useRef<boolean>(false);
  const lastValidRangeRef = useRef<Range | null>(null);
  const isDismissingKeyboardRef = useRef<boolean>(false);

  const handleCopySource = useCallback(async () => {
    try {
      if (
        typeof navigator !== "undefined" &&
        navigator.clipboard &&
        typeof navigator.clipboard.writeText === "function"
      ) {
        await navigator.clipboard.writeText(value);
        setCopyStatus("copied");
        setTimeout(() => setCopyStatus("idle"), 2000);
      } else {
        // Fallback: document.execCommand copy
        let copied = false;
        let tempTextArea: HTMLTextAreaElement | null = null;
        try {
          tempTextArea = document.createElement("textarea");
          tempTextArea.value = value;
          tempTextArea.style.position = "fixed";
          tempTextArea.style.opacity = "0";
          document.body.appendChild(tempTextArea);
          tempTextArea.select();
          copied = document.execCommand("copy");
        } catch {
          copied = false;
        } finally {
          if (tempTextArea) {
            tempTextArea.remove();
          }
        }
        if (copied) {
          setCopyStatus("copied");
          setTimeout(() => setCopyStatus("idle"), 2000);
        } else {
          setCopyStatus("error");
          setTimeout(() => setCopyStatus("idle"), 3000);
        }
      }
    } catch {
      setCopyStatus("error");
      setTimeout(() => setCopyStatus("idle"), 3000);
    }
  }, [value]);

  const handleOpenMathNode = useCallback((span: HTMLElement, isNew = false) => {
    if (disabledRef.current) return;
    isDismissingKeyboardRef.current = false;
    clearVirtualKeyboardDismissalProtection();
    const currentLatex = span.dataset.latex || "";
    setActiveMathNode({ element: span, latex: currentLatex, isNew });
    setDialogLatex(currentLatex);
    setDialogError(null);
  }, []);

  const checkEmpty = useCallback(() => {
    if (!editorRef.current) return;
    const hasText = Boolean(editorRef.current.textContent?.trim());
    const hasMath = Boolean(editorRef.current.querySelector(".inline-math-node"));
    if (!hasText && !hasMath) {
      editorRef.current.setAttribute("data-empty", "true");
    } else {
      editorRef.current.removeAttribute("data-empty");
    }
  }, []);

  // Update floating popover position anchored directly to the active math node
  useEffect(() => {
    if (!activeMathNode?.element) {
      setPopoverPos(null);
      return;
    }

    const updatePosition = () => {
      const rect = activeMathNode.element.getBoundingClientRect();
      const popoverWidth = 390;
      const keyboard = window.mathVirtualKeyboard;
      const keyboardTop = keyboard?.visible && keyboard.boundingRect.height > 0
        ? keyboard.boundingRect.top : window.innerHeight;
      const viewport = window.visualViewport;
      const minTop = (viewport?.offsetTop ?? 0) + 16;
      const viewportBottom = Math.min(window.innerHeight, viewport ? viewport.offsetTop + viewport.height : window.innerHeight, keyboardTop);
      const maxHeight = Math.max(0, viewportBottom - minTop - 16);
      const popoverHeight = Math.min(popoverRef.current?.scrollHeight ?? 480, maxHeight);

      let left = rect.left;
      if (left + popoverWidth > window.innerWidth - 16) {
        left = window.innerWidth - popoverWidth - 16;
      }
      if (left < 16) left = 16;

      let top = rect.bottom + 6;
      if (top + popoverHeight > viewportBottom - 16 && rect.top > popoverHeight + minTop) {
        top = rect.top - popoverHeight - 6;
      }
      top = Math.max(minTop, Math.min(top, viewportBottom - popoverHeight - 16));

      setPopoverPos(previous => previous?.top === top && previous.left === left && previous.maxHeight === maxHeight
        ? previous : { top, left, maxHeight });
    };

    updatePosition();
    window.addEventListener("scroll", updatePosition, true);
    window.addEventListener("resize", updatePosition);
    window.visualViewport?.addEventListener("resize", updatePosition);
    window.visualViewport?.addEventListener("scroll", updatePosition);
    // MathLive loads only when a math field is first opened.
    const bindKeyboard = () => {
      window.mathVirtualKeyboard?.addEventListener("geometrychange", updatePosition);
      updatePosition();
    };
    bindKeyboard();
    let disposed = false;
    void window.customElements.whenDefined("math-field").then(() => { if (!disposed) bindKeyboard(); });
    return () => {
      disposed = true;
      window.mathVirtualKeyboard?.removeEventListener("geometrychange", updatePosition);
      window.visualViewport?.removeEventListener("resize", updatePosition);
      window.visualViewport?.removeEventListener("scroll", updatePosition);
      window.removeEventListener("scroll", updatePosition, true);
      window.removeEventListener("resize", updatePosition);
    };
  }, [activeMathNode]);

  // Hydrate DOM on initial mount or external value changes
  useEffect(() => {
    if (viewMode !== "visual") return;
    // Ignore only an echo of the DOM we just emitted. An unchanged local
    // input can leave this flag set until a genuinely external update (OCR,
    // restored draft) arrives; that update still needs to hydrate the editor.
    if (isLocalChangeRef.current && !disabled && editorRef.current &&
      serializeEditorDom(editorRef.current, singleLine) === value) {
      isLocalChangeRef.current = false;
      checkEmpty();
      return;
    }
    lastValidRangeRef.current = null;
    isLocalChangeRef.current = false;
    if (editorRef.current) {
      hydrateEditorDom(editorRef.current, value, disabled ? undefined : (span) =>
        handleOpenMathNode(span, false));
      checkEmpty();
    }
  }, [value, viewMode, disabled, singleLine, handleOpenMathNode, checkEmpty]);

  useEffect(() => {
    if (!disabled || !activeMathNode) return;
    hideVirtualKeyboard();
    clearVirtualKeyboardDismissalProtection();
    setActiveMathNode(null);
    setDialogLatex("");
    setDialogError(null);
  }, [disabled, activeMathNode]);

  // Keep track of the last valid selection range belonging to the editor
  useEffect(() => {
    const handleSelectionChange = () => {
      const container = editorRef.current;
      if (!container) return;
      const sel = window.getSelection();
      if (sel && sel.rangeCount > 0) {
        const range = sel.getRangeAt(0);
        if (
          container.contains(range.startContainer) &&
          container.contains(range.endContainer)
        ) {
          lastValidRangeRef.current = range.cloneRange();
        }
      }
    };

    document.addEventListener("selectionchange", handleSelectionChange);
    return () => {
      document.removeEventListener("selectionchange", handleSelectionChange);
      lastValidRangeRef.current = null;
    };
  }, []);

  const getEffectiveTargetRange = useCallback((container: HTMLElement): Range => {
    const sel = window.getSelection();
    // 1. If active selection is inside editor container, prioritize and save it
    if (
      sel &&
      sel.rangeCount > 0 &&
      container.contains(sel.anchorNode) &&
      container.contains(sel.focusNode)
    ) {
      const liveRange = sel.getRangeAt(0);
      lastValidRangeRef.current = liveRange.cloneRange();
      return liveRange;
    }

    // 2. If saved range is valid and inside container, restore it
    if (
      lastValidRangeRef.current &&
      container.contains(lastValidRangeRef.current.startContainer) &&
      container.contains(lastValidRangeRef.current.endContainer)
    ) {
      const restoredRange = lastValidRangeRef.current.cloneRange();
      if (sel) {
        sel.removeAllRanges();
        sel.addRange(restoredRange);
      }
      return restoredRange;
    }

    // 3. Fallback: collapse to end of container
    const fallbackRange = document.createRange();
    fallbackRange.selectNodeContents(container);
    fallbackRange.collapse(false);
    if (sel) {
      sel.removeAllRanges();
      sel.addRange(fallbackRange);
    }
    lastValidRangeRef.current = fallbackRange.cloneRange();
    return fallbackRange;
  }, []);

  // Insert inline math node at current browser caret
  const handleInsertMathAtCursor = useCallback(() => {
    if (disabled || viewMode !== "visual") return;
    const container = editorRef.current;
    if (!container) return;

    // 1. Get/clone target range BEFORE container.focus()
    const targetRange = getEffectiveTargetRange(container);

    // 2. Focus editor container
    container.focus();

    // 3. Restore target range into selection while editor is focused
    const sel = window.getSelection();
    if (sel) {
      sel.removeAllRanges();
      sel.addRange(targetRange);
    }

    // 4. Create and insert math node at target range
    const mathSpan = createMathSpan("", (span) =>
      handleOpenMathNode(span, false)
    );
    mathSpan.dataset.isNew = "true";

    targetRange.deleteContents();
    targetRange.insertNode(mathSpan);

    // 5. Place afterRange into selection at the very end
    const afterRange = document.createRange();
    afterRange.setStartAfter(mathSpan);
    afterRange.collapse(true);
    if (sel) {
      sel.removeAllRanges();
      sel.addRange(afterRange);
    }
    lastValidRangeRef.current = afterRange.cloneRange();

    handleOpenMathNode(mathSpan, true);
    checkEmpty();
  }, [disabled, viewMode, getEffectiveTargetRange, handleOpenMathNode, checkEmpty]);

  const insertLatexAtCursor = useCallback(
    (latexToInsert: string) => {
      if (disabled || viewMode !== "visual") return;
      const container = editorRef.current;
      if (!container) return;

      // 1. Get/clone target range BEFORE container.focus()
      const targetRange = getEffectiveTargetRange(container);

      // 2. Focus editor container
      container.focus();

      // 3. Restore target range into selection while editor is focused
      const sel = window.getSelection();
      if (sel) {
        sel.removeAllRanges();
        sel.addRange(targetRange);
      }

      // 4. Clean formula and insert math node
      const clean = cleanFormulaForInsertion(latexToInsert);
      const mathSpan = createMathSpan(clean, (span) =>
        handleOpenMathNode(span, false)
      );

      targetRange.deleteContents();
      targetRange.insertNode(mathSpan);

      // 5. Place afterRange into selection at the very end
      const afterRange = document.createRange();
      afterRange.setStartAfter(mathSpan);
      afterRange.collapse(true);
      if (sel) {
        sel.removeAllRanges();
        sel.addRange(afterRange);
      }
      lastValidRangeRef.current = afterRange.cloneRange();

      isLocalChangeRef.current = true;
      const serialized = serializeEditorDom(container);
      onChange(serialized);
      checkEmpty();
    },
    [disabled, viewMode, getEffectiveTargetRange, handleOpenMathNode, onChange, checkEmpty]
  );

  const insertTextAtCursor = useCallback(
    (textToInsert: string) => {
      if (disabled || viewMode !== "visual") return;
      const container = editorRef.current;
      if (!container) return;

      // 1. Get/clone target range BEFORE container.focus()
      const targetRange = getEffectiveTargetRange(container);

      // 2. Focus editor container
      container.focus();

      // 3. Restore target range into selection while editor is focused
      const sel = window.getSelection();
      if (sel) {
        sel.removeAllRanges();
        sel.addRange(targetRange);
      }

      // 4. Insert text node at target range
      const textNode = document.createTextNode(textToInsert);
      targetRange.deleteContents();
      targetRange.insertNode(textNode);

      // 5. Place afterRange into selection at the very end
      const afterRange = document.createRange();
      afterRange.setStartAfter(textNode);
      afterRange.collapse(true);
      if (sel) {
        sel.removeAllRanges();
        sel.addRange(afterRange);
      }
      lastValidRangeRef.current = afterRange.cloneRange();

      isLocalChangeRef.current = true;
      const serialized = serializeEditorDom(container);
      onChange(serialized);
      checkEmpty();
    },
    [disabled, viewMode, getEffectiveTargetRange, onChange, checkEmpty]
  );

  useImperativeHandle(ref, () => ({
    insertLatex: (latex: string) => {
      insertLatexAtCursor(latex);
    },
    insertText: (text: string) => {
      insertTextAtCursor(text);
    },
    focus: () => {
      editorRef.current?.focus();
    },
    clear: () => {
      if (disabled || viewMode !== "visual" || !editorRef.current) return;
      if (activeMathNode) hideVirtualKeyboard();
      clearVirtualKeyboardDismissalProtection();
      isDismissingKeyboardRef.current = false;
      setActiveMathNode(null);
      setDialogLatex("");
      setDialogError(null);
      lastValidRangeRef.current = null;
      editorRef.current.replaceChildren();
      isLocalChangeRef.current = true;
      onChange("");
      checkEmpty();
    },
  }));

  // Handle typing inside contenteditable
  const handleEditorKeyDown = (e: React.KeyboardEvent<HTMLDivElement>) => {
    if (disabled) return;

    if (singleLine && e.key === "Enter") {
      e.preventDefault();
      return;
    }

    // Trigger math insertion on "$" or "Ctrl+M"
    if (e.key === "$" || (e.ctrlKey && (e.key === "m" || e.key === "M"))) {
      e.preventDefault();
      handleInsertMathAtCursor();
      return;
    }
  };

  // Event delegation: clicking any inline math node opens the in-place editor
  const handleEditorClick = (e: React.MouseEvent<HTMLDivElement>) => {
    if (disabled) return;
    const target = e.target as HTMLElement;
    const mathNode = target.closest<HTMLElement>(".inline-math-node");
    if (mathNode && editorRef.current?.contains(mathNode)) {
      e.preventDefault();
      e.stopPropagation();
      handleOpenMathNode(mathNode, false);
    }
  };

  const handleEditorInput = () => {
    if (disabled || !editorRef.current) return;
    isLocalChangeRef.current = true;
    const serialized = serializeEditorDom(editorRef.current, singleLine);
    onChange(serialized);
    checkEmpty();
  };

  // Handle paste in visual mode
  const handleEditorPaste = (e: React.ClipboardEvent<HTMLDivElement>) => {
    if (disabled) return;
    let text = e.clipboardData.getData("text/plain");
    if (singleLine) {
      text = text.replace(/[\r\n]+/g, " ");
    }
    if (text.includes("$")) {
      e.preventDefault();
      const sel = window.getSelection();
      if (!sel || sel.rangeCount === 0 || !editorRef.current) return;

      const range = sel.getRangeAt(0);
      range.deleteContents();

      const tempContainer = document.createElement("div");
      hydrateEditorDom(tempContainer, text, (span) =>
        handleOpenMathNode(span, false)
      );

      const frag = document.createDocumentFragment();
      while (tempContainer.firstChild) {
        frag.appendChild(tempContainer.firstChild);
      }
      range.insertNode(frag);

      isLocalChangeRef.current = true;
      const serialized = serializeEditorDom(editorRef.current, singleLine);
      onChange(serialized);
      checkEmpty();
    } else if (singleLine && /[\r\n]/.test(e.clipboardData.getData("text/plain"))) {
      e.preventDefault();
      document.execCommand("insertText", false, text);
      isLocalChangeRef.current = true;
      const serialized = serializeEditorDom(editorRef.current!, singleLine);
      onChange(serialized);
      checkEmpty();
    }
  };

  // Confirm and commit formula from the popover
  const handleConfirmMath = () => {
    if (disabledRef.current || !activeMathNode || !editorRef.current) return;

    const validation = validateAndCleanFormula(dialogLatex);
    if (!validation.isComplete || !validation.cleanLatex) {
      setDialogError(
        validation.error ||
          "Công thức chưa hoàn thành hoặc cú pháp không hợp lệ. Vui lòng kiểm tra lại."
      );
      return;
    }

    const { element } = activeMathNode;
    element.dataset.latex = validation.cleanLatex;
    delete element.dataset.isNew;

    try {
      const html = katex.renderToString(validation.cleanLatex, {
        throwOnError: false,
        displayMode: element.dataset.mathDisplay === "true",
        trust: false,
        maxExpand: 100,
        maxSize: 10,
        output: "htmlAndMathml",
      });
      element.innerHTML = `<span class="katex-rendered pointer-events-none">${html}</span>`;
    } catch {
      element.innerHTML = `<span class="katex-fallback font-mono text-xs text-rose-300 pointer-events-none">${validation.cleanLatex}</span>`;
    }

    // Return focus to editor and position caret in text node right after the confirmed formula node
    hideVirtualKeyboard();
    isDismissingKeyboardRef.current = false;
    clearVirtualKeyboardDismissalProtection();
    if (editorRef.current) {
      editorRef.current.focus();
    }
    const sel = window.getSelection();
    if (sel && editorRef.current) {
      let nextNode = element.nextSibling;
      if (!nextNode || nextNode.nodeType !== 3) {
        nextNode = document.createTextNode("");
        element.after(nextNode);
      }
      const range = document.createRange();
      range.setStart(nextNode, 0);
      range.setEnd(nextNode, 0);
      sel.removeAllRanges();
      sel.addRange(range);
      lastValidRangeRef.current = range.cloneRange();
    }

    setActiveMathNode(null);
    setDialogLatex("");
    setDialogError(null);

    isLocalChangeRef.current = true;
    const serialized = serializeEditorDom(editorRef.current, singleLine);
    onChange(serialized);
    checkEmpty();
  };

  // Delete math node
  const handleDeleteMath = () => {
    if (disabledRef.current) return;
    hideVirtualKeyboard();
    isDismissingKeyboardRef.current = false;
    clearVirtualKeyboardDismissalProtection();
    if (!activeMathNode || !editorRef.current) return;
    const el = activeMathNode.element;
    el.remove();

    setActiveMathNode(null);
    setDialogLatex("");
    setDialogError(null);

    isLocalChangeRef.current = true;
    const serialized = serializeEditorDom(editorRef.current, singleLine);
    onChange(serialized);
    checkEmpty();
    if (editorRef.current) {
      editorRef.current.focus();
    }
  };

  // Cancel popover (removes uncommitted new node cleanly)
  const handleCancelMath = () => {
    isDismissingKeyboardRef.current = false;
    clearVirtualKeyboardDismissalProtection();
    hideVirtualKeyboard();
    if (!activeMathNode) return;
    if (activeMathNode.isNew && !disabledRef.current) {
      activeMathNode.element.remove();
      if (editorRef.current) {
        isLocalChangeRef.current = true;
        onChange(serializeEditorDom(editorRef.current, singleLine));
        checkEmpty();
      }
    }
    setActiveMathNode(null);
    setDialogLatex("");
    setDialogError(null);
    if (editorRef.current && !disabledRef.current) {
      editorRef.current.focus();
    }
  };

  const handleBackdropPointerDown = (e: React.PointerEvent) => {
    if (isVirtualKeyboardVisible() || isVirtualKeyboardDismissalActive()) {
      isDismissingKeyboardRef.current = true;
      e.preventDefault();
      e.stopPropagation();
      hideVirtualKeyboard();
    }
  };

  const handleBackdropMouseDown = (e: React.MouseEvent) => {
    if (
      isDismissingKeyboardRef.current ||
      isVirtualKeyboardVisible() ||
      isVirtualKeyboardDismissalActive()
    ) {
      isDismissingKeyboardRef.current = true;
      e.preventDefault();
      e.stopPropagation();
    }
  };

  const handleBackdropClick = (e: React.MouseEvent) => {
    e.preventDefault();
    e.stopPropagation();

    // 1. One-shot dismissal check: if virtual keyboard was visible or dismissed during this click gesture,
    // only dismiss the virtual keyboard and keep the formula editor open.
    // Crucially: do NOT call markVirtualKeyboardDismissed() here, preventing any renewal/extension!
    const wasDismissing =
      isDismissingKeyboardRef.current ||
      isVirtualKeyboardVisible() ||
      consumeVirtualKeyboardDismissalProtection();

    isDismissingKeyboardRef.current = false;
    clearVirtualKeyboardDismissalProtection();

    if (wasDismissing) {
      hideVirtualKeyboard();
      return;
    }

    // 2. Click #2 (or normal click when no keyboard was up):
    // If user already composed a valid formula, auto-commit it rather than destroying it
    if (dialogLatex.trim()) {
      const validation = validateAndCleanFormula(dialogLatex);
      if (validation.isComplete && validation.cleanLatex) {
        handleConfirmMath();
        return;
      }
      // If formula is incomplete, do NOT destroy it! Keep popover open and inform user
      setDialogError(
        validation.error ||
          "Công thức chưa hoàn thành. Vui lòng hoàn thành công thức hoặc bấm nút '✕' để hủy."
      );
      return;
    }

    // 3. Otherwise (completely empty formula with no keyboard), cancel and dismiss popover cleanly
    handleCancelMath();
  };

  const formulaDiagnostics = validateTextMathFormulas(value);
  const firstDiag = formulaDiagnostics[0];
  const hasIncompleteFormulas = Boolean(firstDiag);

  const containerTokens: React.CSSProperties = (() => {
    switch (variant) {
      case "teacher":
        return {
          "--rme-border": "var(--th-border-subtle, #cbd5e1)",
          "--rme-border-focus": "var(--th-primary, #0d9488)",
          "--rme-surface": "var(--th-surface, #ffffff)",
          "--rme-surface-subtle": "var(--th-surface-subtle, #edf2f7)",
          "--rme-surface-toolbar": "var(--th-surface-ground, #e5edf5)",
          "--rme-text": "var(--th-text-primary, #0f172a)",
          "--rme-text-muted": "var(--th-text-secondary, #64748b)",
          "--rme-accent": "var(--th-primary, #0d9488)",
          "--rme-badge-bg": "rgba(13, 148, 136, 0.12)",
          "--rme-badge-border": "rgba(13, 148, 136, 0.3)",
          "--rme-badge-text": "var(--th-teal, #0d9488)",
          "--rme-math-bg": "rgba(13, 148, 136, 0.12)",
          "--rme-math-border": "rgba(13, 148, 136, 0.35)",
          "--rme-math-text": "var(--th-teal, #0f766e)",
        } as React.CSSProperties;

      case "student":
        return {
          "--rme-border": "var(--student-border, #E8E2D5)",
          "--rme-border-focus": "var(--student-brand, #6746E8)",
          "--rme-surface": "var(--student-surface, #FFFFFF)",
          "--rme-surface-subtle": "var(--student-surface-subtle, #F5F1E8)",
          "--rme-surface-toolbar": "var(--student-canvas, #FBF8F1)",
          "--rme-text": "var(--student-ink, #172033)",
          "--rme-text-muted": "var(--student-muted, #667085)",
          "--rme-accent": "var(--student-brand, #6746E8)",
          "--rme-badge-bg": "var(--student-brand-soft, #F1EEFD)",
          "--rme-badge-border": "var(--student-brand-border, #D8CFFC)",
          "--rme-badge-text": "var(--student-brand, #6746E8)",
          "--rme-math-bg": "var(--student-brand-soft, rgba(103, 70, 232, 0.1))",
          "--rme-math-border": "var(--student-brand-border, rgba(103, 70, 232, 0.3))",
          "--rme-math-text": "var(--student-brand, #6746E8)",
        } as React.CSSProperties;

      case "neutral":
        return {
          "--rme-border": "#cbd5e1",
          "--rme-border-focus": "#6366f1",
          "--rme-surface": "#ffffff",
          "--rme-surface-subtle": "#f8fafc",
          "--rme-surface-toolbar": "#f1f5f9",
          "--rme-text": "#0f172a",
          "--rme-text-muted": "#64748b",
          "--rme-accent": "#6366f1",
          "--rme-badge-bg": "rgba(99, 102, 241, 0.1)",
          "--rme-badge-border": "rgba(99, 102, 241, 0.25)",
          "--rme-badge-text": "#6366f1",
          "--rme-math-bg": "rgba(99, 102, 241, 0.08)",
          "--rme-math-border": "rgba(99, 102, 241, 0.3)",
          "--rme-math-text": "#4f46e5",
        } as React.CSSProperties;

      case "center-manager":
      default:
        return {
          "--rme-border": "var(--cm-border-subtle, #334155)",
          "--rme-border-focus": "var(--cm-cyan, #06b6d4)",
          "--rme-surface": "var(--cm-surface-subtle, #0f172a)",
          "--rme-surface-subtle": "var(--cm-surface-subtle, #0f172a)",
          "--rme-surface-toolbar": "var(--cm-surface, rgba(0, 0, 0, 0.2))",
          "--rme-text": "var(--cm-text, #f8fafc)",
          "--rme-text-muted": "var(--cm-text-muted, #94a3b8)",
          "--rme-accent": "var(--cm-cyan, #06b6d4)",
          "--rme-badge-bg": "rgba(6, 182, 212, 0.1)",
          "--rme-badge-border": "rgba(6, 182, 212, 0.3)",
          "--rme-badge-text": "var(--cm-cyan, #22d3ee)",
          "--rme-math-bg": "rgba(6, 182, 212, 0.15)",
          "--rme-math-border": "rgba(6, 182, 212, 0.35)",
          "--rme-math-text": "var(--cm-cyan, #67e8f9)",
        } as React.CSSProperties;
    }
  })();

  return (
    <div
      style={containerTokens}
      className={`rich-math-editor group flex flex-col rounded-xl border border-[var(--rme-border)] bg-[var(--rme-surface)] transition-all focus-within:border-[var(--rme-border-focus)] focus-within:ring-1 focus-within:ring-[var(--rme-border-focus)] ${className}`}
    >
      {/* Micro-toolbar */}
      <div className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 border-b border-[var(--rme-border)] bg-[var(--rme-surface-toolbar)] text-xs select-none">
        <div className="flex min-w-0 flex-wrap items-center gap-2">
          {label && variant !== "student" && (
            <span className="font-semibold text-[var(--rme-text-muted)] tracking-wider uppercase text-[11px]">
              {label}
            </span>
          )}
          <span
            className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-[10px] font-medium border"
            style={{
              backgroundColor: "var(--rme-badge-bg)",
              borderColor: "var(--rme-badge-border)",
              color: "var(--rme-badge-text)",
            }}
          >
            {variant === "student" ? "Văn bản & công thức" : "WYSIWYG"}
          </span>
          {hasIncompleteFormulas && (
            <span
              className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-[10px] font-bold bg-rose-950/70 border border-rose-500/50 text-rose-300 animate-pulse"
              title={firstDiag?.message}
            >
              ⚠️{" "}
              {firstDiag?.type === "unclosed-delimiter"
                ? "Dấu công thức chưa đóng"
                : firstDiag?.type === "empty-formula"
                ? "Công thức rỗng"
                : firstDiag?.type === "invalid-syntax"
                ? "Lỗi cú pháp LaTeX"
                : firstDiag?.type === "unwrapped-latex"
                ? "LaTeX chưa đặt trong công thức"
                : "Có công thức chưa điền xong"}
            </span>
          )}
        </div>

        <div className="flex items-center gap-2">
          {viewMode === "visual" && !disabled && (
            <button
              type="button"
              onClick={handleInsertMathAtCursor}
              className="inline-flex items-center gap-1 px-2.5 py-1 rounded-md text-xs font-semibold border transition-colors cursor-pointer"
              style={{
                backgroundColor: "var(--rme-badge-bg)",
                borderColor: "var(--rme-badge-border)",
                color: "var(--rme-badge-text)",
              }}
              title="Chèn công thức toán tại con trỏ (hoặc gõ $ hoặc phím tắt Ctrl+M)"
            >
              <span>+ Σ</span>
              <span>Chèn công thức</span>
              <kbd className="hidden sm:inline-block ml-1 text-[10px] font-mono px-1 py-0.2 bg-black/20 rounded opacity-80">
                $ / Ctrl+M
              </kbd>
            </button>
          )}

          {/* Hide Source Mode for Student actors; For Teacher/CenterManager, provide read-only "Xem mã" */}
          {variant !== "student" && (
            <button
              type="button"
              id={id ? `${id}-toggle-source` : undefined}
              onClick={() => {
                if (viewMode === "visual") {
                  setViewMode("source");
                } else {
                  setViewMode("visual");
                }
              }}
              className="text-[11px] font-medium text-[var(--rme-text-muted)] hover:text-[var(--rme-text)] px-2 py-0.5 rounded hover:bg-white/5 transition-colors cursor-pointer"
              title="Chuyển đổi giữa chế độ trực quan WYSIWYG và xem mã nguồn $...$"
            >
              {viewMode === "visual" ? "📄 Xem mã" : "👁️ Trực quan"}
            </button>
          )}
        </div>
      </div>

      {/* Surface Area */}
      <div className="relative p-3">
        {viewMode === "visual" ? (
          <div
            id={id}
            ref={editorRef}
            contentEditable={!disabled}
            suppressContentEditableWarning
            onClick={handleEditorClick}
            onKeyDown={handleEditorKeyDown}
            onInput={handleEditorInput}
            onPaste={handleEditorPaste}
            onFocus={onFocus}
            data-placeholder={placeholder}
            role="textbox"
            aria-multiline={!singleLine}
            aria-label={label || placeholder}
            style={{ minHeight }}
            className={`rich-math-content-editable outline-none text-sm text-[var(--rme-text)] leading-relaxed select-text font-sans ${
              disabled ? "opacity-60 cursor-not-allowed" : "cursor-text"
            }`}
          />
        ) : (
          <div className="space-y-2">
            <div className="flex items-center justify-between px-2.5 py-1 rounded bg-black/10 dark:bg-white/5 text-xs text-[var(--rme-text-muted)] border border-black/5 dark:border-white/5">
              <span className="font-medium text-[11px]">Chế độ xem mã (Chỉ đọc)</span>
              <button
                type="button"
                id={id ? `${id}-copy-source` : undefined}
                onClick={handleCopySource}
                aria-live="polite"
                className={`px-2 py-0.5 rounded text-[11px] font-medium transition-colors cursor-pointer ${
                  copyStatus === "copied"
                    ? "bg-emerald-500/20 text-emerald-400"
                    : copyStatus === "error"
                    ? "bg-rose-500/20 text-rose-400"
                    : "bg-black/10 hover:bg-black/20 dark:bg-white/10 dark:hover:bg-white/20 text-[var(--rme-text)]"
                }`}
                title="Sao chép toàn bộ mã nguồn vào clipboard"
              >
                {copyStatus === "copied"
                  ? "✓ Đã sao chép"
                  : copyStatus === "error"
                  ? "⚠️ Không thể sao chép"
                  : "📋 Sao chép"}
              </button>
            </div>
            <textarea
              id={id}
              value={value}
              readOnly
              onFocus={onFocus}
              style={{ minHeight }}
              rows={singleLine ? 1 : 4}
              placeholder={placeholder}
              className="w-full bg-transparent outline-none font-mono text-xs text-[var(--rme-text)] leading-relaxed resize-y opacity-90 cursor-default"
            />
          </div>
        )}
      </div>

      {/* In-place Anchored Math Editing Popover (No fullscreen blur veil!) */}
      {!disabled && activeMathNode && popoverPos && (
        <>
          {/* Transparent click-catcher to dismiss popover on outside click without obscuring text */}
          <div
            className="fixed inset-0 z-40 bg-transparent"
            onPointerDown={handleBackdropPointerDown}
            onMouseDown={handleBackdropMouseDown}
            onClick={handleBackdropClick}
            aria-hidden="true"
          />

          {(() => {
            const popoverTheme = resolveRichMathPopoverTheme(variant, isDark);

            return (
              <div
                role="dialog"
                aria-modal="true"
                aria-label="Chỉnh sửa công thức toán học"
                style={{
                  top: `${popoverPos.top}px`,
                  maxHeight: popoverPos.maxHeight,
                  left: `${popoverPos.left}px`,
                  overflowX: "hidden",
                }}
                ref={popoverRef}
                className={`fixed z-50 overflow-y-auto w-[390px] max-w-[92vw] rounded-2xl border p-4 space-y-3 backdrop-blur-md animate-scale-in shadow-2xl rich-math-popover ${
                  popoverTheme.isDark
                    ? `dark bg-slate-900/98 text-slate-100 ${popoverTheme.popoverBorder} ${popoverTheme.popoverShadow}`
                    : `bg-white/98 text-slate-800 ${popoverTheme.popoverBorder} ${popoverTheme.popoverShadow}`
                }`}
                onClick={(e) => e.stopPropagation()}
              >
                <div className={`flex items-center justify-between pb-2 border-b ${popoverTheme.isDark ? "border-slate-800" : "border-slate-100"}`}>
                  <div className="flex items-center gap-2">
                    <span className={`px-1.5 py-0.5 rounded-md border font-bold text-xs ${popoverTheme.badgeBg}`}>
                      Σ
                    </span>
                    <h4 className={`text-xs font-semibold ${popoverTheme.isDark ? "text-white" : "text-slate-900"}`}>
                      Soạn công thức (MathLive)
                    </h4>
                  </div>
                  <button
                    type="button"
                    onClick={handleCancelMath}
                    aria-label="Đóng popover"
                    className={`p-1 rounded-lg transition-colors cursor-pointer text-xs ${
                      popoverTheme.isDark ? "text-slate-400 hover:text-white hover:bg-slate-800" : "text-slate-400 hover:text-slate-700 hover:bg-slate-100"
                    }`}
                  >
                    ✕
                  </button>
                </div>

                {/* Error banner */}
                {dialogError && (
                  <div
                    role="alert"
                    className={`rounded-lg p-2 text-xs flex items-center gap-1.5 ${
                      popoverTheme.isDark
                        ? "bg-rose-950/80 border border-rose-500/50 text-rose-200"
                        : "bg-rose-50 border border-rose-200 text-rose-700"
                    }`}
                  >
                    <span>⚠️</span>
                    <span>{dialogError}</span>
                  </div>
                )}

                {/* MathLive Input with onCommit (Enter) and onCancel (Escape) */}
                <div className="space-y-1">
                  <label className={`block text-[11px] font-semibold uppercase tracking-wider ${popoverTheme.isDark ? "text-slate-300" : "text-slate-600"}`}>
                    Nhập công thức trực quan
                  </label>
                  <div className={`rounded-xl border p-1.5 transition-all ${popoverTheme.isDark ? "bg-slate-950 text-white" : "bg-slate-50/70 text-slate-900"} ${popoverTheme.inputBorder}`}>
                    <VisualMathField
                      value={dialogLatex}
                      onChange={(latex) => {
                        setDialogLatex(latex);
                        if (dialogError) setDialogError(null);
                      }}
                      onCommit={handleConfirmMath}
                      onCancel={handleCancelMath}
                      placeholder="Gõ công thức hoặc chọn ký hiệu..."
                      autoFocus
                      showToolbar={false}
                      compact={true}
                    />
                  </div>
                </div>

                {/* Live KaTeX Preview and Placeholder / Syntax Indicator */}
                <div className={`rounded-lg border p-2 space-y-1 ${popoverTheme.previewBox}`}>
                  <div className={`flex items-center justify-between text-[10px] ${popoverTheme.isDark ? "text-slate-400" : "text-slate-500"}`}>
                    <span>Xem trước kết quả:</span>
                    {dialogLatex ? (
                      (() => {
                        const validation = validateAndCleanFormula(dialogLatex);
                        if (validation.hasPlaceholder) {
                          return (
                            <span className="text-rose-500 font-semibold">
                              Chưa hoàn thành (\placeholder)
                            </span>
                          );
                        }
                        if (!validation.isComplete) {
                          return (
                            <span className="text-amber-500 font-semibold">
                              ⚠️ Lỗi cú pháp
                            </span>
                          );
                        }
                        return (
                          <span className="text-emerald-500 font-semibold">
                            ✓ Hợp lệ
                          </span>
                        );
                      })()
                    ) : (
                      <span>(trống)</span>
                    )}
                  </div>
                  <div className={`min-h-[28px] flex items-center justify-center text-sm overflow-x-auto py-1 font-medium ${popoverTheme.previewFormulaColor}`}>
                    {dialogLatex ? (
                      (() => {
                        const clean = cleanFormulaForInsertion(dialogLatex);
                        try {
                          const html = katex.renderToString(clean, {
                            throwOnError: false,
                            displayMode: activeMathNode?.element.dataset.mathDisplay === "true",
                            trust: false,
                            maxExpand: 100,
                            maxSize: 10,
                          });
                          return (
                            <span
                              dangerouslySetInnerHTML={{ __html: html }}
                            />
                          );
                        } catch {
                          return (
                            <span className="text-xs text-rose-500 font-mono">
                              {dialogLatex}
                            </span>
                          );
                        }
                      })()
                    ) : (
                      <span className={`text-xs italic ${popoverTheme.isDark ? "text-slate-500" : "text-slate-400"}`}>
                        Chưa có công thức
                      </span>
                    )}
                  </div>
                </div>

                {/* Actions */}
                <div className="flex items-center justify-between pt-1">
                  {!activeMathNode.isNew ? (
                    <button
                      type="button"
                      onClick={handleDeleteMath}
                      className={`px-2.5 py-1 text-xs font-medium rounded-lg transition-colors cursor-pointer ${
                        popoverTheme.isDark ? "text-rose-400 hover:text-rose-300 hover:bg-rose-950/50" : "text-rose-600 hover:text-rose-700 hover:bg-rose-50"
                      }`}
                    >
                      Xóa công thức
                    </button>
                  ) : (
                    <div />
                  )}

                  <div className="flex items-center gap-2">
                    <button
                      type="button"
                      onClick={handleCancelMath}
                      className={`px-3 py-1 text-xs font-semibold rounded-lg transition-colors cursor-pointer ${
                        popoverTheme.isDark ? "text-slate-400 hover:text-white hover:bg-slate-800" : "text-slate-600 hover:text-slate-900 hover:bg-slate-100"
                      }`}
                    >
                      Hủy (Esc)
                    </button>
                    <button
                      type="button"
                      onClick={handleConfirmMath}
                      disabled={
                        !dialogLatex.trim() ||
                        !validateAndCleanFormula(dialogLatex).isComplete
                      }
                      className={`px-3.5 py-1 text-xs font-semibold rounded-lg shadow-sm transition-all flex items-center gap-1.5 ${
                        !dialogLatex.trim() ||
                        !validateAndCleanFormula(dialogLatex).isComplete
                          ? popoverTheme.isDark
                            ? "bg-slate-800 text-slate-500 cursor-not-allowed opacity-50"
                            : "bg-slate-200 text-slate-400 cursor-not-allowed opacity-60"
                          : `${popoverTheme.confirmBtn} font-bold cursor-pointer`
                      }`}
                    >
                      <span>Hoàn tất</span>
                      <kbd className="text-[10px] opacity-75 font-mono">Enter</kbd>
                    </button>
                  </div>
                </div>
              </div>
            );
          })()}
        </>
      )}
    </div>
  );
});

RichMathEditor.displayName = "RichMathEditor";
