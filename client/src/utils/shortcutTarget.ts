/**
 * True when a page-wide shortcut must stay out of the way (#286): the person is typing, where Ctrl+Left and the like move the
 * caret, or a dialog is open and the page behind it is not what they are acting on.
 */
export function shortcutsPaused(event: KeyboardEvent): boolean {
  const target = event.target instanceof HTMLElement ? event.target : null;
  const typing = !!target?.closest('input, textarea, select, [contenteditable]:not([contenteditable="false"])');
  return typing || document.querySelector('[role="dialog"], [role="alertdialog"]') !== null;
}
