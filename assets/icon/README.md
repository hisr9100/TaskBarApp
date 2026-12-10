# アプリアイコン

`build-icon.py` が描画ソースです。図形はスクリプト内のコードで描いています。

## 再生成

リポジトリルートで次を実行します（Python 3 と Pillow が必要）。

```
py assets\icon\build-icon.py
```

出力:

- `src/TaskBarApp/Resources/app.ico`: 16/20/24/32/40/48/64/256px のマルチサイズ ICO（256px は PNG、それ以外は 32bit ARGB の BMP）
- `assets/icon/app-icon-256.png`: 256px のプレビュー

## デザイン

- 背景: 濃紺の角丸四角 `#1E2B3C`
- ヘッドホン: 白 `#FFFFFF`
- 電池: 緑 `#3DDC84`（残量約75%）
- 24px 以下（16/20/24px）は電池を塗りつぶしにし、図形を 1/16 グリッドに揃えた簡略版
- 20px と 40px は 125% / 250% DPI の通知領域（スモールアイコン）用
