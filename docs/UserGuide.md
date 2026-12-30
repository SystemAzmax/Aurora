# Aurora Wallpaper Changer User Guide

English | [日本語](UserGuide_ja.md)

Aurora Wallpaper Changer sets images from the folders you choose for each monitor as your wallpaper, and changes them at the interval you set.
It runs in the notification area (system tray).

- [1. Getting Started](#1-getting-started)
- [2. Settings Window](#2-settings-window)
- [3. Tray Menu](#3-tray-menu)
- [4. Troubleshooting](#4-troubleshooting)
- [5. Uninstalling](#5-uninstalling)
- [Contact](#contact)

## 1. Getting Started

### Start the App

Start "Aurora Wallpaper Changer" from the Start menu.
The first time you start it, the Settings window opens because no wallpaper folders are set yet.

Closing the Settings window does not exit the app. It keeps running in the notification area and keeps changing wallpapers.
To exit the app, right-click the tray icon and choose "Exit".

### Find the Tray Icon

The icon appears at the right end of the taskbar, near the clock.
If you can't see it, select "^" (Show hidden icons) on the taskbar. The icon is there.

To keep it visible, drag the icon from "^" to the taskbar near the clock.

- Double-click the icon to open the Settings window.
- Right-click the icon to open the menu (see [3. Tray Menu](#3-tray-menu)).
- Point to the icon to see the change interval and whether changes are paused.
- If you start the app again from the Start menu, a second copy doesn't start. The Settings window opens instead.

### Set Wallpaper Folders

1. In "Monitors" on the left side of the Settings window, select the monitor to set up.
   If you're not sure which monitor is which, select "Identify" to show a number on the screen of each monitor.
2. Under "Wallpaper folders", select "Add" and choose a folder of images to use as wallpapers.
   You can add more than one folder. To also use images in folders inside it (subfolders), turn on "Include subfolders".
3. Choose a layout: Single image, 2 × 2 tiles, 4 × 4 tiles, or Span.
4. Set up the other monitors in the same way.

Supported images are JPG / JPEG / PNG / BMP / WEBP / HEIC / HEIF / AVIF.
Settings are saved and applied to your wallpapers as soon as you change them. There is no Save button.
The bar at the bottom of the Settings window shows the result of what you did.

## 2. Settings Window

In the Settings window, you select a monitor on the left and set it up on the right.
Items on the right marked "(all monitors)" are the same no matter which monitor is selected.

### Monitors

| Item | Description |
| --- | --- |
| Identify | Shows a number on the screen of each monitor. The numbers match the list on the left |
| Detect monitors | Reloads the monitor list. Use it when a monitor you connected isn't in the list |

When you connect or disconnect monitors, the app notices and updates the list.
If you reconnect the same model to a different port, its previous settings are carried over.

### Wallpaper Folders and Layout

| Layout | Description |
| --- | --- |
| Single image | Shows one image on the whole screen |
| 2 × 2 tiles | Shows 4 images at once in a 2 × 2 grid |
| 4 × 4 tiles | Shows 16 images at once in a 4 × 4 grid |
| Span | Shows one image across multiple monitors |

#### Single Image

Use "Fit" to choose how the image fits each monitor.

| Fit | Description |
| --- | --- |
| Use the Windows setting | Sets the image as is and shows it with the fit chosen in Windows "Personalization > Background" (this Windows setting applies to all monitors). HEIC and AVIF images are converted to match this fit |
| Fill | Scales the image to cover the whole screen and crops the overflow around the center |
| Fit | Scales the image so that all of it fits on the screen, with black margins. Portrait photos are shown without being cut off |
| Fit with blurred margins | Like Fit, shows all of the image, but fills the margins with a blurred copy of the image. Portrait photos fill the screen without being cut off |
| Stretch | Stretches the image to fill the screen, changing its aspect ratio |
| Center | Shows the image at its original size in the center. Images larger than the screen are cropped around the center, and margins are black |

#### 2 × 2 Tiles and 4 × 4 Tiles

- You can set folders separately for the top left, top right, bottom left, and bottom right.
  With 2 × 2 tiles, each folder setting is used for one tile. With 4 × 4 tiles, it is used for a section of 2 × 2 tiles. Both layouts share the same settings.
- If no tile has folders, images are chosen from the single-image folders.
- Once any tile has folders, tiles without folders are left blank.
- You can also choose "Fit in tiles" (Fill the tiles or Show the whole image), the tile "Spacing", the "Spacing color", and the "Blank tile and margin color".

#### Span

- One image is split across the monitors set to Span, to match the position of each monitor.
- The positions follow the monitor arrangement in Windows "Settings > System > Display". Monitor bezels are not taken into account.
- Folders, subfolder search, selection, and fit (Fill all monitors or Show the whole image) are shared by all monitors set to Span.

### Preview (Current Wallpaper)

Shows the current wallpaper of the selected monitor.
Use "Previous wallpaper" and "Next wallpaper" to change the wallpaper of that monitor only.

### Changing (All Monitors)

| Item | Description |
| --- | --- |
| Change every | How often the wallpaper changes. Enter a whole number and a unit (min or hr), from 1 minute to 24 hours. The default is 30 minutes |
| Don't change while a full-screen app is running | Waits during full-screen games, videos, and presentations, and changes after they end |
| Don't change on battery power | Waits while a laptop or other PC is unplugged, and changes after it is plugged in |
| Also use the main display's wallpaper for the lock screen | Each time the wallpaper changes, the lock screen shows the same image. Off by default |
| Refresh all wallpapers | Reloads the wallpaper folders and picks new wallpapers for all monitors. Use it after adding images to a folder |

The two waiting options are on by default. Manual changes, such as "Next wallpaper", happen right away even when they are on.

When "Also use the main display's wallpaper for the lock screen" is on, starting with the next wallpaper change, the lock screen shows the wallpaper of the main display (for tiles and other layouts, the combined image). While the wallpaper is hidden, the lock screen doesn't change either.

> **Note**: Turning this on replaces your previous lock screen (an image you chose, or Windows spotlight). Turning it off again doesn't bring it back from this app. To restore it, choose it again in Windows Settings > Personalization > Lock screen.

### Selection

| Selection | Description |
| --- | --- |
| Random | Shows images from the folders in random order. No image is repeated until all of them have been shown, and the app remembers where it was even after you exit it |
| In order | Shows images one by one in file path order |

You can narrow down the images with the following two options (for each monitor; both are off by default).
If no image meets the options, images are chosen without them. They aren't used with Span.

| Option | Description |
| --- | --- |
| Only choose images that match the monitor orientation | Chooses landscape images for landscape monitors and portrait images for portrait monitors. With tiles, matches the shape of each tile. Square images match both |
| Don't choose images that are too small | Skips images that would need to be enlarged more than 2x to fit the screen (or the tile), because they look blurry when enlarged |

With these options, the app checks image sizes each time it chooses, so changing wallpapers may take a little longer when the folders are on a network.
Images that can't be read (damaged files, or formats whose extension isn't installed) are also skipped.

### Copy Settings from Another Monitor

Copies the wallpaper folders, layout, fit, selection, and other settings of a previous monitor (including monitors that aren't connected now)
to the selected monitor, for example when you get a new monitor.

### Hidden Images (All Monitors)

A list of images you hid with "Don't show this image" in the tray menu.
Select "Show again" to use an image as a wallpaper again, or "Open location" to open the folder that contains it.

### Startup and Logs

| Item | Description |
| --- | --- |
| Start automatically with Windows | When on, the app starts when you sign in to Windows and begins changing wallpapers. Off by default |
| Open log folder | Opens the folder that contains the app's activity logs. Logs are kept for 14 days |

Logs record the locations of images and folders, which may include your Windows user name and folder names.
If you share logs with someone to report a problem, check them for names you don't want others to see. Logs are only saved on this PC and are never sent anywhere.

### Export and Import Settings

Export your settings to a file to import them on another PC or after reinstalling the app.

- "Export settings" saves the current settings to a `.json` file.
- "Import settings" asks you to confirm, then replaces all current settings with the settings in the file you choose.
  If the file includes network folders (such as `\\server\share`), the confirmation lists them with a warning.
  Windows may send your sign-in credentials to a server when the app accesses its folder, so if someone else gave you the file, check that you know every server.
- "Start automatically with Windows" and the wallpaper history (images you can go back to with "Previous wallpaper") are not included.
- Importing doesn't change "Also use the main display's wallpaper for the lock screen" or whether the wallpaper is hidden. They stay as they are on this PC.
- If your monitors are different from when you exported, settings are applied automatically to monitors of the same model.
  Settings for the other monitors can be used with "Copy settings from another monitor".

### Appearance and Language

| Item | Description |
| --- | --- |
| Theme | Choose "Use Windows setting", "Light", or "Dark". The change takes effect right away. "Use Windows setting" by default |
| Display language | Choose "Use Windows setting", "日本語" (Japanese), or "English". "Use Windows setting" uses Japanese if Windows is in Japanese, and English otherwise. "Use Windows setting" by default |

The display language changes after you restart the app. After you change it, select "Restart now" to restart right away.
You can't select it while wallpapers are changing. Logs are always written in Japanese.

### App Information

| Item | Description |
| --- | --- |
| About this app | Shows the app version and other information |
| License information | Shows the licenses of the software this app uses |
| User guide | Opens this page (the user guide) in your web browser |
| Release notes | Shows what changed in each version in your web browser |
| More apps | Shows other apps by this app's developer in your web browser |
| Rate this app | Opens the ratings and reviews page in the Microsoft Store |

## 3. Tray Menu

Right-click the tray icon to open the following menu.

| Menu | Description |
| --- | --- |
| Next wallpaper | Changes the wallpaper on all monitors to the next image |
| Previous wallpaper | Goes back to the previous wallpaper on all monitors |
| Refresh all wallpapers | Reloads the wallpaper folders and picks new wallpapers for all monitors |
| Don't show this image | Choose a shown image to stop using it as a wallpaper and replace it with another image (you can undo this in "Hidden images" in Settings) |
| Open image location | Choose a shown image to open File Explorer with the image selected |
| Hide wallpaper / Show wallpaper | Hides the wallpaper so that the desktop shows only the Windows background color. Automatic changes also stop while it's hidden, and the item changes to "Show wallpaper". You can also press Ctrl+Alt+H to hide or show it |
| Pause / Resume | Stops automatic changes. While paused, the item changes to "Resume" |
| Settings | Opens the Settings window |
| Exit | Exits the app |

For a monitor with tiles, "Don't show this image" and "Open image location" let you choose a tile first, then the image.

If you exit the app or restart your PC while the wallpaper is hidden, it stays hidden the next time the app starts.
While it's hidden, the items that change wallpapers, such as "Next wallpaper", aren't available. Wallpapers you change in Settings appear when you show the wallpaper again.
If another app uses Ctrl+Alt+H, the shortcut key doesn't work (the key isn't shown in the menu). Use the tray menu instead.

## 4. Troubleshooting

### Nothing Appears When I Start the App

The app runs in the notification area. Check whether the icon is under "^" on the taskbar (see [Find the Tray Icon](#find-the-tray-icon)).
Starting the app again from the Start menu opens the Settings window.

### Wallpapers Don't Change Automatically

Check the following:

- Point to the icon and check whether it says "paused". If it does, choose "Resume" in the menu.
- Check whether a full-screen app (a game, video, presentation, and so on) is running. The wallpaper changes after it ends.
- Check whether your laptop is plugged in. The app waits while running on battery power.
  To change wallpapers without waiting, turn off the two options in "Changing".
- Check that the monitor has wallpaper folders and that the folders contain supported images (JPG / JPEG / PNG / BMP / WEBP / HEIC / HEIF / AVIF).

### WEBP, HEIC, or AVIF Images Aren't Shown

Reading WEBP, HEIC (HEIF), and AVIF images requires support for the format (an extension) in Windows.
If it isn't installed, install the following from the Microsoft Store:

- WEBP: "WebP Image Extensions" (included in Windows 11)
- HEIC (such as photos taken with an iPhone): "HEIF Image Extensions" and "HEVC Video Extensions"
- AVIF: "AV1 Video Extension"

HEIC and AVIF images are converted to an image that fits the monitor resolution before they're set as the wallpaper, even when a single image is shown.
When "Fit" is set to "Use the Windows setting", they follow the Windows fit setting at the time they're converted.

### I Can't Turn On "Start automatically with Windows"

If you turned off startup for the app in Windows Settings or Task Manager, you can't turn it on from the app.
Turn on "Aurora Wallpaper Changer" in Windows "Settings > Apps > Startup".
If an administrator has blocked startup apps (for example, on a work PC), you can't turn it on.

### I Replaced or Reconnected a Monitor

If you reconnect the same model to a different port, its settings are carried over automatically.
For a new monitor, use "Copy settings from another monitor" to copy the settings of the previous monitor.

### I Want to Move My Settings to Another PC

Use [Export and Import Settings](#export-and-import-settings).

## 5. Uninstalling

In the Start menu, right-click "Aurora Wallpaper Changer" and choose "Uninstall".

- Information the app saved on your PC, such as settings, wallpaper history, and logs, is also deleted.
  To keep your settings for later, save them with "Export settings" before uninstalling.
- Your wallpaper does not go back to the original one. Set it again in Windows "Settings > Personalization > Background".
- If "Also use the main display's wallpaper for the lock screen" was on, your lock screen does not go back to the original one either. Choose it again in Windows "Settings > Personalization > Lock screen".

## Contact

To report a bug or make a request, please use [GitHub Issues](https://github.com/SystemAzmax/Aurora/issues).
For privacy, see the [Privacy Policy](PrivacyPolicy.md).
