# Random Character Options 0.1.5 — preview

Built by Rodney Wells (WatersEdge).

For Slay the Spire 2 **v0.114.0 on Windows**.

- **Fixed for game v0.114.0.** The update creates the Random button before it is initialized, which crashed the options panel partway through setup. Text below the character list (Include all, status messages) never appeared, and the Random button was never hooked up, so immediate reveal stopped rolling. The panel is now built after the game initializes its buttons, and every roster check skips buttons without a character.
- If the game reselects a remembered Random pick while **Immediately** is on, the mod now rolls right away instead of leaving the screen without a selection.
- **Redesigned panel.** No scroll bar: every character is listed and the panel grows to fit, scaling down only if it would leave the screen. Uses the game's own fonts, gold toggle switches, a segmented Immediately / At lock-in control, an included counter (for example 5 / 6), faded excluded characters, hover and focus highlights, and a drop shadow. The dice button stays highlighted while the panel is open. Include all is disabled when everything is already included.
- **New about card.** The **?** button opens a styled in-game card (matching the panel) explaining inclusion, both reveal modes, vanilla behavior and controls. Close it with **Got it**, **Esc**, or a click outside.
- Credit now reads **Built by Rodney Wells (WatersEdge).**
