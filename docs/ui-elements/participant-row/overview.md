# Participant row — overview

## Purpose

A participant row gives one compact identity summary inside the lobby roster. It answers five questions: who the participant is, whether they are the host or local user, which drone they selected, whether they are ready or which role they currently hold, and what the relative connection quality looks like.

## Visible content

- A circular avatar, or a neutral person fallback if no safe image is available.
- A small crown above the host avatar.
- The display name, with `(You)` beside the local participant.
- A drone thumbnail and drone display name, with a fallback when unavailable.
  Clicking an available thumbnail opens the same image in a much larger owned
  preview window; clicking another participant reuses that window.
- `Ready`/waiting information in the lobby, or Evader/Hunter role during a match.
- A signal indicator and optional latency number at the far right.

Long names are shortened with an ellipsis. Missing or malformed pictures do not remove the participant; they show fallbacks. Rows retain identical height so the list stays aligned.

## Color meaning

Green indicates ready, blue identifies an Evader-related role, and red identifies a Hunter-related role. The host uses an accent border/crown treatment. Text and icon differences accompany color so the meaning is not color-only.
