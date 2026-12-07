# Troubleshooting

## The laptop screen stays off

- Press your shortcut twice quickly.
- If ScreenOff is not running: press **Win+P** and choose **PC screen only**.
- Or restart the PC: Windows always starts on the laptop screen.

## The screen turns back on by itself

ScreenOff checks every second and switches the panel off again after Win+P, the lid, sleep or a driver reset.
If it keeps coming back, check that the driver shows as installed in Settings > Virtual display driver.

## Only a black cover, not a real screen-off

The SudoVDA driver is missing. Install it from Settings > Virtual display driver.

## The controller combo does nothing

Open Settings > Controller > **Change** and press your buttons. If nothing lights up, ScreenOff cannot see the
controller: report it with the [controller form](https://github.com/DubeyAgAstyA-2007/ScreenOff/issues/new?template=2-controller_problem.yml).

## "The shortcut is already used"

Another app registered the same key combination. Pick a different one in Settings > Keyboard.

## Windows warns about the download

See [Installation](Installation#the-windows-warning).

Still stuck? Ask in [Discussions > Q&A](https://github.com/DubeyAgAstyA-2007/ScreenOff/discussions/categories/q-a).
