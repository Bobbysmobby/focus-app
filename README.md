# Focus

Focus turns the screen gray, closes apps you mark as blocked, and closes every web browser except Chrome. It also blocks adult, gambling, dating, and pirate sites, and it locks Google, Bing, and DuckDuckGo search to strict safe mode. YouTube is strict during the week and moderate on Saturday and Sunday in Singapore. Videos stay blocked until 12:00pm Singapore time every day. Online chess, browser games, pirate streaming mirrors, PC game stores, game launchers, and torrent clients stay blocked all day.

It is for one person, on Windows 10 or Windows 11. The download is not signed, so Windows shows an “unknown publisher” warning the first time it runs. The window icon, the tray icon, the installer, and the Start menu shortcut use the Focus icon.

## Install

1. Download **Focus-Setup.exe** from the successful GitHub Actions run (the **Focus-Setup** artifact). GitHub wraps that file in a zip; open the zip and run the Setup inside it.
2. If you already have Focus, you do not need to uninstall first. Double-click the new Setup. It replaces the copy in Program Files.
3. If Windows says **Windows protected your PC**, click **More info**, then **Run anyway**.
4. Approve the permission question and click through the steps. Setup starts Focus itself. There is no “Start Focus” box to tick.
5. The screen should go gray, and a Focus icon appears by the clock. You do not open the program.

After a restart, sign in. Gray, app blocking, and site filtering should already be on, without you opening Focus.

Once this version is on the main branch, later copies arrive by themselves. Focus checks GitHub every few hours, and when you turn the PC on. It only installs a newer setup from this project's releases, and only after the checksum matches. If GitHub cannot be reached, or the file does not match, the copy you have keeps running. Your lists and any 24-hour wait are kept. An update is not a way to turn Focus off. The window shows the version, and a notification says when an update finished. Updates do not start from a pull request. They start after the change is merged to main.

Uninstall is locked. Settings may not show an Uninstall button. To remove Focus, open the Focus window, choose **Uninstall Focus**, wait 24 hours, then remove it from Settings during the following hour. You can cancel the wait.

Closing the window does not turn Focus off. There is no Quit. If Focus is ended, the background service starts it again within a couple of seconds and puts the gray back. The service starts when Windows starts, before anyone signs in, and it starts Focus in each signed-in session (including unlock and a remote sign-in). A sign-in shortcut is only a backup.

## Upgrade from an unzipped test folder

1. Double-click **Focus-Setup.exe** and approve Windows. You do not need to quit first; this version has no Quit.
2. Setup replaces the old "start when I sign in" entry, so the unzipped folder will not start on its own anymore.
3. Delete that old folder (for example `Downloads\Focus` or `Documents\Focus`). Program Files is the copy that matters now.

## What this version does

- Watches which app is in front and switches the whole screen between colour and gray. Unknown apps are gray.
- You can put an app on the colour list, on a gray list, or on a blocked list. Blocked apps are closed.
- **Edge, Firefox, Brave, Opera, and other browsers are always closed**, even if they were renamed. Chrome stays available. Windows pieces that use a browser engine in the background (Settings, widgets, WebView2) keep working.
- Known VPN programs (NordVPN, ExpressVPN, Proton, Mullvad, WireGuard, OpenVPN, and similar) are closed. A VPN that only looks like ordinary web traffic cannot be spotted this way.
- A local DNS filter blocks adult, gambling, dating, and pirate sites for every app, not only Chrome. Lists are downloaded in the background and kept on the PC. If a download fails, the last saved list stays. Safe search still applies.
- **Search is locked.** Google (including country sites such as google.co.uk and google.com.sg), Bing, and DuckDuckGo are forced into strict safe mode, including image and video search. YouTube uses strict Restricted Mode from Monday through Friday, and moderate Restricted Mode from Saturday 00:00 through Sunday 23:59 Singapore time, so history and documentary videos stay viewable on the weekend after noon. The PC's time zone does not change this. Focus checks at least every minute. If the Windows clock is more than five minutes away from a time check on the internet, Focus uses the internet time. If that check cannot be reached, it uses the Windows clock. If the time cannot be read, videos stay blocked. Yahoo search, Ecosia, Brave Search, Qwant, Startpage, Yandex, and Baidu search are blocked because they cannot be locked the same way. Gmail, Google Docs, Drive, Maps, and the YouTube video servers are left alone after noon. The YouTube mode follows the Singapore weekend on its own.
- **Videos stay blocked until 12:00pm Singapore time, every day.** From 00:00:00 through 11:59:59 Singapore time, Focus blocks YouTube, Vimeo, Twitch, TikTok, Netflix, and other video sites and embed players, including videos embedded in Notion or Google Docs. The Windows hosts file stops pointing YouTube at Restricted Mode during those hours, so the block is not skipped. At 12:00pm the hosts file goes back to Restricted Mode (strict on weekdays, moderate on weekends). Notion, Google Docs, Google Search, Gmail, GitHub, Zoom, Google Meet, Microsoft Teams, and WhatsApp keep working. Standalone players such as VLC, Windows Media Player, Movies & TV, mpv, PotPlayer, and MPC-HC are closed during the same hours. There is no switch to turn this off.
- **Online chess, browser games, pirate streaming, and PC game downloads stay blocked all day.** Chess sites, named `.io` games, game portals, pirate movie/TV/anime mirrors, Steam, Epic, Riot, Roblox, torrent sites, and similar download pages do not load at any hour. The `.io` ending itself is not blocked: `github.io`, `cursor.io`, `socket.io`, and `shields.io` stay open. Steam, Epic, Riot, Roblox, Minecraft, qBittorrent, uTorrent, and the other listed launchers and torrent clients are closed, including a renamed copy that still carries the original file name, product name, or install path. Chrome, Focus, Zoom, Teams, WhatsApp, and Notion stay open. There is no switch to turn this off.
- **Cloudflare for Families is on by default.** Domain names that Focus allows are sent to Cloudflare (1.1.1.3, then 1.0.0.3). Turning it off waits 24 hours. Turning it on is immediate. The lists on this PC still apply when it is off, and lookups then use regular Cloudflare (1.1.1.1). If the family servers cannot be reached, Focus tries regular Cloudflare and tells you once. Focus does not send the address to any other category service.
- An on-device check looks at the site name and the window title. Nothing from that check is saved or sent. It is cautious: “sex education”, “breast cancer”, “sexual reproduction”, and place names such as Essex stay available. A clear adult brand is blocked on its own.
- You can add extra sites to block. You are not asked for a YouTube channel list.
- Each block shows one notification, at most every 30 seconds. The text does not include the site, so the notification history is not a browsing log. The site simply does not load.
- Chrome and Edge are told, by a Windows policy, to turn off DNS-over-HTTPS, turn off Incognito and Guest, force Google SafeSearch, and force YouTube Restricted Mode (strict on weekdays, moderate on a Singapore weekend). Google Search **Short videos** (`udm=39` and `udm=short_vids`) is blocked by the Chrome and Edge URLBlocklist policy. Normal Google Search, including All, Images, Shopping, and AI Mode, stays open. The policy is stored in the 64-bit key `HKLM\SOFTWARE\Policies\Google\Chrome`. That key and its URLBlocklist subkey stay readable by the signed-in user, so Chrome can load IncognitoModeAvailability and the other policies. Incognito stays off in the menu, with Ctrl+Shift+N, with `--incognito`, and on the taskbar right-click menu. Close Chrome and open it once after this update so it loads the policy. Focus writes that policy again about every 30 seconds, and when the mode changes it also rewrites the hosts file and clears the DNS cache. These policies work on a normal Windows 11 Pro PC with no work or school account. Firefox is best-effort.
- **Right Ctrl + Right Shift** shows colour for 15 seconds. You can use it as often as you like. Pressing the keys again during those 15 seconds does not add time.
- If the colour filter is switched off in Settings, or with Windows+Ctrl+C, Focus turns it back on and turns that hotkey off.
- The background service restarts if it fails. A standard user account cannot stop it. An administrator still can.
- Anything that loosens Focus waits 24 hours, with a countdown in the window. You can cancel during the wait. Blocking a new app or site is immediate. The wait uses a clock that does not follow the Windows clock, plus a time check on the internet. Changing the clock does not make it finish sooner. The 24 hours count while Focus is running, including while the laptop is asleep. A full shutdown pauses the wait. Turning grayscale off, turning app blocking off, allowing an app or site in colour, unblocking something, turning off Cloudflare for Families, and uninstalling all use this wait.

Your lists are stored in `%AppData%\Focus\policy.json`. The service keeps its own copy in `%ProgramData%\Focus\policy.json`. Downloaded site lists are cached in `%ProgramData%\Focus\lists`. A short log, with no web addresses, is in `%LocalAppData%\Focus\logs\agent.log` and `%ProgramData%\Focus\logs\service.log`.

## Site lists

The lists are not stored in this repository. Focus downloads them onto the PC:

- [HaGeZi DNS blocklists](https://github.com/hagezi/dns-blocklists) (NSFW, gambling, anti-piracy), GPL-3.0
- [OISD NSFW](https://github.com/sjhgvr/oisd), GPL-3.0
- [Steven Black hosts](https://github.com/StevenBlack/hosts), the porn and gambling category files only (MIT). The big combined hosts file is not used, so ordinary sites are not swept up with it.

A small built-in set (a few adult, dating, and pirate names, plus well-known DNS-over-HTTPS servers) is part of Focus and still applies if the download has not finished.

## What to check on your PC

This project is built and unit-tested without a Windows desktop, so the screen, DNS, and browser policies are not verified here. Please try these on the PC.

- [ ] Restart the PC, sign in, and do not open Focus. The screen should be gray, and a blocked app should still close.
- [ ] In Chrome, search Google Images for something adult. SafeSearch should show nothing useful.
- [ ] Try the image or video tab on Google or Bing. It should stay locked the same way.
- [ ] Open a known adult site. It should not load. One notification may appear, without the site name.
- [ ] On a Monday–Friday in Singapore, YouTube is in strict Restricted Mode. On Saturday or Sunday, play a history or documentary video. It should play. This is not a channel allow-list. Moving the Windows clock by more than five minutes does not by itself change the mode while the internet time check works.
- [ ] Before 12:00pm Singapore time, YouTube, a Vimeo or YouTube embed in Notion or Google Docs, and VLC should not play. Google Docs, Notion, Gmail, Zoom, and Google Meet should still open. At 12:00pm, YouTube should return to Restricted Mode for that Singapore day.
- [ ] After 12:00pm Singapore time, chess.com, poki.com, agar.io, a pirate streaming mirror, and the Steam store should still not load. github.io, cursor.io, Notion, Google Docs, IMDb, and Wikipedia should still open. Steam, Epic Games Launcher, and qBittorrent should close. Chrome, Zoom, and Notion should stay open.
- [ ] Open Edge. It should close. Open Chrome. It should stay. Open Settings or the widgets board. Windows should keep working.
- [ ] In Chrome settings, DNS-over-HTTPS should stay off. Incognito should be unavailable. Right-click Chrome on the taskbar: there should be no New Incognito window. Ctrl+Shift+N should not open Incognito.
- [ ] In Chrome, a normal Google search should still show All, Images, Shopping, and AI Mode. Opening Short videos, or a search URL with `udm=39` or `udm=short_vids`, should be blocked.
- [ ] Copy a blocked program, rename the copy, and start it. It should still close.
- [ ] There is no Quit on the tray icon. End Focus.exe in Task Manager. It should come back within a couple of seconds, and the screen should go gray again.
- [ ] Press Right Ctrl and Right Shift. Colour for about 15 seconds. Press them again during the 15 seconds: the countdown should not jump back up.
- [ ] Choose **Turn off grayscale**. The screen stays gray, and the window shows a countdown of about 24 hours. Cancel it. The countdown goes away.
- [ ] Put an app on the colour list. It should not turn colour yet. A 24-hour row appears. Block a different app. That one should close immediately.
- [ ] Turn off **Cloudflare for Families**. It should stay on, with a countdown. Turn it back on if a row is waiting by cancelling that row.
- [ ] Open Settings, Apps, Focus. There should be no Uninstall button, or uninstall should refuse and tell you to wait.
- [ ] Set the Windows clock forward a day. The countdown should not jump to zero. Set it back. Focus should still be on.

## What this version does not do

- A VPN or proxy that hides inside ordinary encrypted web traffic cannot be fully stopped.
- The on-device check is cautious and will miss some bad pages, on purpose, so it does not block health and school pages.
- Firefox policies are best-effort.
- Full-screen video, HDR, and games can only be judged on the real PC.
- If the Magnification gray method is the one in use, ending Focus.exe drops the gray until the service starts Focus again (about a second). Color Filters stays gray across that gap.
- An administrator can still stop the service, take ownership of the Focus folders, and delete them. A standard user cannot. Safe Mode, another admin account, or booting from USB also gets around this. The locks stop casual edits and a normal uninstall. They are not a guarantee against the person who owns the PC.
- The hosts file is put back if it is edited while Focus is running. DNS and the browser policies are put back if they are changed. If the site filter itself breaks, browsing is left open.
- The one-hour colour button (2 uses a day) is not in this version. The 15-second reveal is.

## If the screen is stuck gray

There is no Quit. Use the 15-second colour keys (Right Ctrl + Right Shift). If Focus is not running and the screen is still gray, the service should start it again after you sign in. If the colour filter itself is stuck and Focus is not running, press **Windows + Ctrl + C** once, or turn colour filters off in Settings, Accessibility, Colour filters. While Focus is running it will turn that filter back on.

If site filtering itself breaks, or the local checker cannot look up ordinary sites, Focus puts the previous DNS settings back within about half a minute. Browsing stays open. That is fail-open. Google and Bing search stay on their strict safe servers, and YouTube stays on the mode for the current Singapore day, through the Windows hosts file even then. Before 12:00pm Singapore time those YouTube lines are replaced with a video block, so fail-open does not make morning videos playable. When the day or the noon hour changes, those lines are replaced. Microsoft, GitHub, Cursor, Apple, meta.ai, and common download networks are not pinned and are never black-holed. The names Windows uses to check that the internet is up (including their IPv6 answers) are answered too. Focus points an adapter at itself only when that adapter is not already pointed there, so it does not reset Wi-Fi on a timer.

## How the pieces fit

| Piece | What it is in this version |
| --- | --- |
| `Focus-Setup.exe` | The only file you download. It installs Focus into Program Files and starts it. |
| `Focus.exe` | The one program. Windows starts it in the background, before sign-in, and that background copy starts Focus in your session. The same file also draws the window and the gray screen. |
| `FocusApp.Core` | The rules, the 15-second timer, safe search, and the site check. Tested without Windows. |

The screen is never covered with a gray overlay. Windows itself tints the whole desktop. That is why every monitor changes at once.

For Chrome, Focus reads the address bar and keeps only the site name. It may also read the window title to score a page. Neither is saved or written to the log. Sites you explicitly block are the exception: those names are stored in your list.

## Building

The project is .NET 10. GitHub Actions, on `windows-latest`, builds the solution, runs the unit tests, builds the installer, and uploads `Focus-Setup.exe`.

```bash
dotnet test FocusApp.sln -c Release
dotnet publish src/FocusApp.Agent/FocusApp.Agent.csproj -c Release -r win-x64 --self-contained true -o publish/Focus
```

The unit tests do not open a Windows desktop, so they cannot see the real screen or a real DNS reply.
