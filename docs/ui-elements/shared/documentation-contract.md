# UI documentation contract

Every component folder contains exactly two primary documents.

## `overview.md`

The simple description must answer, in plain language:

1. What is this element for?
2. Where does it appear?
3. What information does it show?
4. When is it visible, hidden, enabled, or replaced?
5. What happens at the minimum and maximum supported content?
6. What should a user understand from its colors, icons, and labels?
7. What must not be inferred from a deterministic preview?

It should avoid implementation names unless they clarify behavior.

## `technical.md`

The technical specification must contain, where applicable:

- scope and non-goals;
- cited source-of-truth files;
- ownership and data flow;
- authored WPF geometry in DIP;
- physical-pixel conversion considerations;
- minimum, maximum, default, step, count, length, age, and timeout bounds;
- layout columns, rows, padding, margins, corner radii, clipping, scrolling, and trimming;
- exact semantic color resources and any intentional literal override;
- typography, icon source, image treatment, and fallback behavior;
- state/visibility/enablement table;
- interaction, mouse, keyboard, focus, automation, and tooltip behavior;
- animations, timing, easing, and reduced-motion behavior;
- persistence and migration behavior;
- trust, validation, privacy, and hostile-input handling;
- empty, malformed, stale, long-text, maximum-content, and failure cases;
- deterministic visual evidence and explicit non-validation statements;
- a component-specific verification checklist.

## Source precedence

When documents disagree, the precedence is:

1. executable source and deterministic tests;
2. `docs/ui-elements/*/technical.md`;
3. `docs/ui-design-system.md`;
4. `docs/ui.md`;
5. screenshots and mock-ups.

The documents should be corrected when source and documentation diverge; this precedence is not permission to leave drift unresolved.
