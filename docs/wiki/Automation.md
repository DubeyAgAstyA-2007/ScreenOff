# Automation

The **Automation** page can change the screen without a shortcut:

| Switch | When |
|---|---|
| Turn off screen when an app or game opens | A program in your list starts. Use **Add...** to pick its `.exe`. |
| Turn off when Remote Play starts | Steam reports a Remote Play session starting. |
| Turn on when Remote Play stops | Steam reports the session ended. |

The Remote Play switches are experimental: ScreenOff reads Steam's own log file, and a Steam update could change
its wording. A program that is already running when ScreenOff starts does not count; only its next start does.

Combine with Settings > Behavior > **Warn 10 s before turning off** to get a chance to cancel.
