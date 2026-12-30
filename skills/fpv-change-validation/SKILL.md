---
name: fpv-change-validation
description: Validate every FPV Chase & Tag visual, interaction, or functional change with measured evidence, affected-state renders, deterministic tests, and a reviewable handoff before declaring completion.
---

# FPV Chase & Tag change validation

Use this workflow for every user-requested change in this repository. It is a
completion gate, not permission to expand scope, publish, release, install, or
exercise real game/network behavior.

## 1. Resolve the requested outcome

- Translate the request into an explicit checklist of visible behavior,
  interaction behavior, unchanged behavior, and affected states.
- Treat supplied screenshots or sketches as visual truth for the properties
  they demonstrate. Distinguish intentional edits from unrelated content in a
  screenshot.
- Identify every affected popup, window, control state, success/failure state,
  hover/pressed state, DPI state, and open/closed interaction before editing.

## 2. Establish a baseline

- Inspect the real implementation and the existing rendered state before
  changing it. Never infer alignment from XAML alone.
- Reuse the established theme, caption controls, spacing tokens, icon font and
  component styles. For a custom window, compare its caption buttons directly
  with `MainWindow`.
- Preserve unrelated behavior and user changes in the worktree.

## 3. Implement the narrow change

- Make the smallest production change that satisfies the checklist.
- Add or update deterministic tests for every behavior change.
- Keep preview-only state inside the existing test-only render harness; do not
  expose product demo switches or ship screenshots in the primary package.

## 4. Render every affected state

- Build the actual Release WPF implementation, then render every affected
  state with `FPVChaseAndTag.UiPreview`. A successful build is not visual proof.
- Open and render every affected popup. Capture enough surrounding context to
  judge its placement; never crop a badge, shadow, focus ring or intentional
  overflow at the control boundary.
- For UI interactions, capture before and after states and exercise the actual
  state transition. For non-visual logic, produce deterministic test or trace
  evidence; add screenshots whenever the behavior has a visible UI result.
- Provide the user with the relevant final screenshots, including distinct
  normal, active, success, failure or open/closed states when they differ.

## 5. Measure, do not eyeball

- For requested centering, calculate both the control center and the visible
  glyph/content bounds at the target DPI. The final bounding-box center must be
  within one physical pixel of the intended center unless the user explicitly
  requests an optical offset.
- For equal spacing, measure every repeated gap. Their physical-pixel spread
  must be at most one pixel at the comparison density.
- For top-right window close buttons, match the `MainWindow` caption control:
  the button occupies the top caption row and its outer top/right edges align
  with the window edge, not an inset content margin.
- For notification badges, measure size, corner anchor and intended overlap.
  Capture with padding so intentional overflow is visible and assert that the
  badge crosses the requested control edge when overlap is requested.
- Use `scripts/measure-raster-bounds.ps1` for thresholded raster bounds and
  centers. Add exact semantic-color assertions to `tests/UiPreviewAssertions.ps1`
  when the geometry or color must remain stable.

## 6. Compare and iterate

- Put each source reference and its matching final render in the same visual
  comparison input. Compare the same state and normalize density/crop.
- Inspect typography, spacing, alignment, colors, icons, copy, caption
  placement, clipping, overflow and interaction affordances.
- Treat any visible P0/P1/P2 mismatch as unfinished. Fix it, rebuild, rerender,
  remeasure and compare again. Record the iteration in `design-qa.md`.
- Run the targeted tests, UI structure tests and the full affected preview
  matrix. Record only validation that actually ran in `docs/test-results.md`.

## 7. Handoff gate

Do not say “done”, “finished”, “fixed” or equivalent until all of these are true:

- the implementation checklist is complete;
- Release build and targeted deterministic tests pass;
- every affected visual state has a final render;
- requested centering, spacing and corner placement have numeric evidence;
- source/final visual comparison has no actionable P0/P1/P2 finding;
- `design-qa.md` ends with exactly `final result: passed`;
- the response embeds or links the useful final screenshots and states any
  unvalidated limitation;
- no commit, push or release is performed unless the user separately requests it.
