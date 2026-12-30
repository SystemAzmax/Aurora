# リリースノート / Release notes

Microsoft Store の「このバージョンの新機能」（listingData の `ReleaseNotes`、1,500 文字まで）に入れる文面を、バージョンごとに残す。新しいバージョンを上に足す。各言語のコードブロックの中身を、そのまま貼り付ける。

## 1.3.0

### 日本語（ja-jp）

```text
【新機能】
・余白をぼかす: 1 枚表示の「表示方法」に「全体を表示（余白をぼかす）」を加えました。写真を切らずに全体を表示し、余白には同じ写真をぼかして表示します。スマートフォンで撮った縦長の写真も、横長の画面いっぱいに表示できます。

【改善】
・「ランダム」で、フォルダの画像をひと通り表示するまで、同じ画像を選ばないようにしました。
・画面の小さい PC や、表示の拡大率が大きい PC で、設定画面の上下が画面の外に出ないようにしました。
・設定画面の項目の名前や操作の結果を、ナレーターなどのスクリーン リーダーが読み上げるようにしました。
・壁紙を隠している間に書き出した設定を読み込むと、自動の切り替えが止まる不具合を直しました。
・設定画面の「アプリの情報」のボタンの幅をそろえ、バージョンの表示を簡潔にしました。
・そのほか、細かな不具合を直しました。
```

### English (en-us)

```text
New features
- Blurred margins: For the single-image layout, you can now choose "Fit with blurred margins" as the fit. It shows the whole photo without cropping and fills the margins with a blurred copy of it, so portrait photos from your phone fill a wide screen.

Improvements
- "Random" no longer repeats an image until all images in your folders have been shown.
- Settings no longer extends beyond the top and bottom of the screen on PCs with a small screen or a high display scale.
- Screen readers such as Narrator now read the names of the options in Settings and the results of your actions.
- Fixed an issue where automatic changes stopped after importing settings that were exported while the wallpaper was hidden.
- In Settings, the buttons under App information now have the same width, and the version is shown more simply.
- Fixed other minor issues.
```

## 1.2.0

### 日本語（ja-jp）

```text
【新機能】
・HEIC・AVIF: iPhone で撮った写真などの HEIC と AVIF の画像も、壁紙に使えるようになりました。画像を読むには、Microsoft Store の「HEIF 画像拡張機能」などが必要です。
・画像の絞り込み: 設定画面の「ランダム設定」で、「モニターの向きに合う画像だけを選ぶ」と「小さすぎる画像を選ばない」をモニターごとに選べるようになりました。
・ロック画面: 「メイン モニターの壁紙をロック画面にも使う」をオンにすると、ロック画面にも同じ画像を表示できるようになりました（既定はオフ）。

【改善】
・通知を Windows の通知で表示し、通知センターに残るようにしました。
・「順送り」で、表示できない画像があると、次の画像に進めなくなる不具合を直しました。
・そのほか、細かな表示を直しました。
```

### English (en-us)

```text
New features
- HEIC and AVIF: You can now use HEIC and AVIF images, such as photos taken with an iPhone, as wallpapers. To read them, you need an extension from the Microsoft Store, such as "HEIF Image Extensions".
- Image filters: In Settings, under Selection, you can now choose "Only choose images that match the monitor orientation" and "Don't choose images that are too small" for each monitor.
- Lock screen: Turn on "Also use the main display's wallpaper for the lock screen" to show the same image on your lock screen (off by default).

Improvements
- Notifications now appear as Windows notifications and stay in the notification center.
- Fixed an issue where "In order" could get stuck on an image that couldn't be shown.
- Fixed other minor display issues.
```

## 1.1.0

### 日本語（ja-jp）

```text
【新機能】
・壁紙を隠す: トレイのメニューまたは Ctrl+Alt+H で、壁紙をすぐに隠して Windows の背景色だけにできます。隠している間は自動で切り替わりません。もう一度選ぶと元に戻ります。
・外観: 設定画面で、テーマを「Windows の設定に合わせる」「ライト」「ダーク」から選べるようになりました。
・表示言語: 「Windows の設定に合わせる」を加えました。言語を変えたときは、設定画面の「今すぐ再起動」ですぐに切り替えられます。

【改善】
・設定ファイルを読み込むとき、ネットワーク上のフォルダが含まれていれば、読み込む前に一覧を表示して確認するようにしました。
・大きな画像を表示するときのメモリの使用量を抑えました。
・壊れた画像や、とても多くの画像があるフォルダでも、安定して動くようにしました。
・英語の Windows で日本語を表示したときなどに、漢字が日本語の字形で表示されるようにしました。
・そのほか、細かな不具合を直しました。
```

### English (en-us)

```text
New features
- Hide wallpaper: Hide your wallpaper instantly from the tray menu or with Ctrl+Alt+H, leaving only the Windows background color. Wallpapers don't change automatically while hidden. Choose it again to show them.
- Appearance: Choose the theme in Settings: Use Windows setting, Light, or Dark.
- Display language: Added "Use Windows setting". When you change the language, select Restart now in Settings to switch right away.

Improvements
- When you import a settings file that includes network folders, the app now lists them and asks you to confirm before importing.
- Reduced memory usage when displaying large images.
- Improved stability with damaged images and folders that contain a very large number of images.
- Kanji now display with Japanese glyphs, for example when the app is shown in Japanese on English Windows.
- Fixed other minor issues.
```

## 1.0.0

最初の公開。/ Initial release.
