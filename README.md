# Focus

Focus turns the screen gray, then lets chosen apps and Chrome sites stay in colour. It also closes apps you mark as blocked, and it closes every web browser except Chrome. Website filtering comes later.

It is for one person, on Windows 10 or Windows 11. The download is not signed, so Windows shows an “unknown publisher” warning the first time it runs.

## Install the test build

1. Put the app in a folder you will keep, for example `Documents\Focus`. Do not run it from inside the zip.
2. Open that folder and double-click `Focus.exe`.
3. If Windows says **Windows protected your PC**, click **More info**, then **Run anyway**.
4. A window opens and a round icon appears by the clock. Most of the screen should turn gray.

Where to download:

- **Easiest, after a numbered release exists:** the [Releases](https://github.com/Bobbysmobby/focus-app/releases) page. Download `Focus-win-x64.zip`.
- **From a pull request or a recent commit:** open the **Actions** tab, open the latest **Build** run that succeeded, and download the **Focus-win-x64** artifact. You need to be signed in to GitHub.

Closing the window does not quit. Focus keeps running. To stop it and put normal colour back, right-click the tray icon and choose **Quit and restore colour**.

“Start Focus when I sign in” is on the first time you run it. After a restart, sign in and Focus should set the colour again without you opening it. The window stays hidden; use the tray icon. Uncheck the box if you only wanted a one-off test. If you move the folder later, run `Focus.exe` once from the new place so the sign-in shortcut points at it.

## Upgrade from the first test build

1. Right-click the Focus icon by the clock and choose **Quit and restore colour**.
2. Download the new zip from the successful GitHub Actions run (the **Focus-win-x64** artifact).
3. Unzip it over the old folder, or into a new folder such as `Documents\Focus`.
4. Double-click `Focus.exe`. If Windows warns you, choose **More info**, then **Run anyway**.
5. Click **Turn on app blocking** and approve the Windows permission question. You only do this once.
6. The window should say app blocking is on.

To stop closing apps, click **Turn off app blocking** and approve Windows again. That removes the background service. The colour controls keep working.

## What this version does

- Watches which app is in front and switches the whole screen between colour and gray. Unknown apps are gray.
- You can put an app on the colour list, on a gray list, or on a blocked list. Blocked apps are closed when app blocking is on.
- In **Chrome**, it reads the address bar and keeps only the site name (for example `docs.google.com`). That name is shown in the window and then forgotten. It is not saved and not written to the log. If the address cannot be read, the screen stays gray.
- A background service, running as Windows itself, is told the moment a program starts and closes blocked ones immediately. It does not sit in a loop checking the process list.
- **Edge, Firefox, Brave, Opera, Vivaldi, Tor, Arc, and the other common browsers are always closed**, including a renamed or copied copy that still has the original program name inside the file. Chrome is not closed.
- Parts of Windows that quietly use a browser engine (the Edge WebView2 runtime, Settings, widgets) are left alone.
- Each block shows a Windows notification with the app's name. If the same app keeps relaunching, the notification waits 30 seconds before it appears again. The app is still closed every time.
- You can mark any other program **full colour**, **gray**, or **blocked** by picking a running program or choosing an `.exe`. A blocked program is remembered by its path, its file hash, and, when the file is signed, its publisher and original file name.
- Other browsers stay gray on screen as well as being closed. Chrome’s colour depends on the site, not on adding `chrome.exe` to the app list.
- **Right Ctrl + Right Shift** shows colour for 15 seconds. You can use it as often as you like. Pressing the keys again during those 15 seconds does not add time. A small number appears in the corner.
- Two ways to make the screen gray, under **Method**:
  - **Magnification** is usually faster. It is on by default.
  - **Color Filters** uses the Windows accessibility colour filter. It can be steadier on an HDR screen. If Focus quits unexpectedly, this one can stay gray until you start Focus again or press Windows+Ctrl+C. Magnification drops back to colour if Focus quits.
- **Compare speed** flickers the screen and shows how long each method took on your PC.

Your lists are stored in `%AppData%\Focus\policy.json`. The service keeps its own copy in `%ProgramData%\Focus\policy.json`. A short log, with no web addresses, is in `%LocalAppData%\Focus\logs\agent.log` and `%ProgramData%\Focus\logs\service.log`.

## What to check on your PC

Try these and note anything that feels slow, flickers, or stays the wrong colour. Full-screen video, HDR, and games can only be judged on the real PC.

- [ ] Switch between two normal apps. Gray should follow within a moment, without the screen flipping twice.
- [ ] Put one app on the colour list. That app is in colour. The other stays gray.
- [ ] Open the Focus window while a colour app is in front. Opening Focus should not turn the screen gray.
- [ ] Minimise, restore, and maximise a window. The colour should still match the app you land on.
- [ ] Use two monitors, if you have them. Both screens change together. Per-screen colour is not possible with the Windows filter.
- [ ] Play a full-screen video. Note whether it goes gray, and whether HDR still looks right.
- [ ] If the picture looks wrong or the screen flashes black, switch **Method** to **Color Filters** and try the video again. Then use **Compare speed** once and note the times.
- [ ] In Chrome, open a normal site. The window should show the site name, not the full address. Add it to the colour list: that site in colour, another site gray.
- [ ] Open a Chrome tab Focus cannot read (or a new tab). The screen should stay gray.
- [ ] Click **Turn on app blocking** and approve Windows. The window should say app blocking is on.
- [ ] Block a normal program, then start it. It should close at once, with one notification. Starting it again immediately should close it without a pile of notifications.
- [ ] Copy that program, rename the copy, and start the copy. It should still close.
- [ ] Open Edge. It should close. Open Chrome. It should stay open.
- [ ] Open Settings or the widgets board. Windows should keep working. Those use a browser engine in the background and must not be closed.
- [ ] Press Right Ctrl and Right Shift. Colour for about 15 seconds, with a small countdown. Press them again during the 15 seconds: the countdown should not jump back up.
- [ ] Sign out and back in, with “Start Focus when I sign in” checked. After sign-in the screen should match whatever is in front, without you opening the window.

## What this version does not do

These are planned, and the lists and the decision order already have a place for them:

- Blocking websites. If that filter later breaks, browsing should keep working (fail open) rather than cut the internet.
- A one-hour colour button, limited to 2 uses a day, that survives restarts.
- Strict focus sessions of 2, 4, 8, or 12 hours, with protection against changing the clock.
- Making Focus hard to turn off. You are an administrator, so a later version’s only built-in way to disable or uninstall it will be a 24-hour delayed unlock. That protection is not in this build. Quitting from the tray icon works immediately and restores colour.

## If the screen is stuck gray

Right-click the Focus icon and choose **Quit and restore colour**. If Focus is not running and the screen is still gray, press **Windows + Ctrl + C**, or turn colour filters off in Settings, Accessibility, Colour filters.

## How the pieces fit

| Piece | What it is in this version |
| --- | --- |
| `Focus.exe` | The tray app you run. It watches the front window, reads Chrome’s address bar, switches gray on or off, and asks Windows once for permission to install blocking. |
| `FocusApp.Core` | The rules, the 15-second timer, and the decision of which apps to close. Tested without Windows. |
| `FocusService.exe` | The background service. After you turn on app blocking, Windows starts it and it closes blocked apps. |
| `FocusDashboard` | A placeholder window. The real dashboard comes later. |

The screen is never covered with a gray overlay. Windows itself tints the whole desktop. That is why every monitor changes at once, and why a video that does not go through the desktop compositor might not change.

Focus does not read window titles. For Chrome it reads the address bar, reduces it to the site name, and drops the rest. Nothing about browsing is written to disk except sites you explicitly add to a list.

## Notes on the design

A few choices differ from the earlier architecture note, on purpose:

- The 15-second colour keys are in this first version, with unlimited uses and no cooldown. Pressing them during a reveal does not extend it. The two-uses-a-day limit belongs to the later one-hour button, not to this 15-second reveal.
- Chrome is read with Windows UI Automation, not a browser extension, because the Chrome Web Store was declined. This can break when Chrome changes its address bar, and it is slower than an extension. If the address cannot be read, the screen stays gray.
- The Windows calls are written out directly instead of generated with CsWin32. Stage 1 only needs a small set (foreground events, the two colour methods, the keyboard hook). A generator can be added when the service starts talking to the firewall and process monitor.
- Settings live in your user profile for now. Later the service will keep them in a protected folder.
- The main path is event-driven: Windows tells Focus when the front window changes, when a window is restored, when the virtual desktop changes, when Chrome’s window title changes, and when the address bar value changes. A 4-second safety check, and a watch on the colour-filter setting, only repair a missed event or a filter flipped with Windows+Ctrl+C. They are not how Focus normally notices an app change.

## Building

The project is .NET 10. GitHub Actions, on `windows-latest`, builds the solution, runs the unit tests, and uploads `Focus-win-x64.zip`. Pushing a tag such as `v0.1.0` also creates a GitHub Release with that zip attached.

On a Windows machine:

```bash
dotnet test FocusApp.sln -c Release
dotnet publish src/FocusApp.Agent/FocusApp.Agent.csproj -c Release -r win-x64 --self-contained true -o publish/Focus
```

The unit tests cover the rules, the 15-second timer, and the “don’t flip the colour twice” logic. They do not open a Windows desktop, so they cannot see the real screen.
