# TaskBarApp

Windows 11 のタスクバー通知領域（システムトレイ）に、Bluetooth イヤホン等のバッテリー残量を表示する WinForms 常駐アプリです。

- デバイスごとに 1 つのトレイアイコンを出し、残量（%）を数字で描画します。
  - 緑: 通常 / 赤: 残量がしきい値（`LowBatteryThreshold`）以下 / 灰色 `--`: 未接続・取得不可
- アイコンにマウスを乗せると、デバイス名・残量・更新時刻をツールチップで表示します。
- 右クリックメニュー: 「今すぐ更新」「設定」（settings.json を開く）「終了」
- 定期更新（既定 60 秒）に加え、Bluetooth の接続・切断を検知すると自動で再取得します。
- 多重起動はできません（2 つ目は何もせずに終了します）。

## 必要環境

- Windows 10 version 2004 (19041) 以降 / Windows 11
- 実行: .NET 10 Desktop Runtime
- ビルド: .NET SDK 10 以降

## ビルド・テスト・実行

リポジトリのルートで:

```
dotnet build
dotnet test
dotnet run --project src/TaskBarApp
```

ビルド済みの exe は `src\TaskBarApp\bin\Debug\net10.0-windows10.0.19041.0\TaskBarApp.exe` です。
起動するとトレイに常駐します。終了はトレイアイコンの右クリックメニュー「終了」から行います。

## ダウンロード

[Releases](https://github.com/hisr9100/TaskBarApp/releases) から `TaskBarApp-vX.Y.Z-win-x64.zip` を取得し、展開した `TaskBarApp.exe` を実行します（.NET ランタイム同梱の単一ファイルなので、.NET のインストールは不要です）。

## バージョンとリリース手順

バージョンはリポジトリ直下の `Directory.Build.props` の `<Version>` で一か所管理しています（右クリックメニューの先頭に表示されます）。

1. `Directory.Build.props` の `<Version>` を上げる（例: `0.1.0` → `0.2.0`）。
2. main に push する。
3. GitHub Actions の Release ワークフローが、テスト → win-x64 単一ファイルの発行 → タグ `v{Version}` と GitHub Release（自動生成のリリースノートと zip 付き）の作成を行います。

同じバージョンのタグが既にある場合は何もしません。Actions 画面から Release ワークフローを手動実行（workflow_dispatch）することもできます。PR と main への push では CI ワークフローがビルドとテストを行います。

## `--dump`（診断出力）

トレイを出さずに、各 Provider（PnP / GATT）の取得結果と診断情報（参照したデバイスノード、プロパティ型、CR コード等）を出力して終了します。
多重起動防止の対象外なので、常駐中でも実行できます。

```
dotnet run --project src/TaskBarApp -- --dump
```

`dotnet run` 経由では出力はターミナル（コンソール画面）に直接表示され、パイプやリダイレクトでは受け取れません。
ファイルに残したい場合は下記の exe 実行か、`dump.txt` を使ってください。

ビルド済み exe を PowerShell から実行する場合:

```
.\TaskBarApp.exe --dump | Out-Host
```

TaskBarApp は WinExe（GUI アプリ）なので、パイプしないと PowerShell が終了を待たずにプロンプトへ戻り、出力が乱れます。
`Start-Process .\TaskBarApp.exe -ArgumentList --dump -Wait -NoNewWindow` でも構いません。

出力例:

```
TaskBarApp --dump  取得時刻: 2026-12-09 15:14:08 +09:00
列: DeviceId  Name  Battery%  Connection  Source  SourceTimestamp

== PnP ==
001122AABBCC  OpenRun Pro 2 by Shokz  60%  Connected  PnP  2026-12-09 15:02:00 +09:00
0011229900AA  Pixel 6 Pro  --  Disconnected  PnP  -
  診断:
    AEP: Classic paired: 5
    ...

== GATT ==
(デバイスなし)
  診断:
    GATT: LE paired: 0
```

残量が取れないと `--`、デバイス側の更新時刻が不明だと `-` になります。
同じ内容が `%AppData%\TaskBarApp\dump.txt` にも保存されます（出力の最後にパスを表示）。終了コードは成功 0、致命的エラー 1 です。

## 設定（settings.json）

場所: `%AppData%\TaskBarApp\settings.json`（初回起動時に既定値で作成されます）。トレイメニューの「設定」で開けます。
**変更はアプリの再起動で反映されます。**

```json
{
  "TargetDevices": [ "00:11:22:AA:BB:CC", "EarFun Free 2" ],
  "LowBatteryThreshold": 20,
  "RefreshIntervalSeconds": 60,
  "EnableGattFallback": true
}
```

| 項目 | 既定値 | 説明 |
| --- | --- | --- |
| `TargetDevices` | `[]` | 表示するデバイス。BT アドレス（`:` / `-` 区切りの有無・大文字小文字は不問）または表示名の完全一致（大文字小文字は不問）。空なら残量が取れた全デバイスを表示します。 |
| `LowBatteryThreshold` | `20` | この値（%）以下でアイコンを赤くします。0〜100 に補正されます。 |
| `RefreshIntervalSeconds` | `60` | 定期更新の間隔（秒）。10 未満は 10 に補正されます。 |
| `EnableGattFallback` | `true` | PnP で残量が取れない BLE デバイスに、GATT Battery Service での取得を試みます。 |

JSON が壊れている場合は既定値で動作し、ファイルは書き換えません（app.log にエラーを記録します）。

## ログ・出力ファイル

| ファイル | 内容 |
| --- | --- |
| `%AppData%\TaskBarApp\app.log` | 動作ログ。1 MB を超えると `app.log.old` に切り替えます。 |
| `%AppData%\TaskBarApp\dump.txt` | 直近の `--dump` の出力。 |
| `%AppData%\TaskBarApp\settings.json` | 設定。 |

## 構成

```
TaskBarApp.sln
src/TaskBarApp/                      アプリ本体 (net10.0-windows10.0.19041.0, WinForms, WinExe)
  Program.cs                         エントリポイント。--dump 判定、多重起動防止、未処理例外ハンドラ、Application.Run
  App/
    TrayApplicationContext.cs        常駐モードの組み立て（設定 → Provider → DeviceStateManager → トレイ）と終了処理
    SingleInstance.cs                名前付き Mutex による多重起動防止
    DumpMode.cs                      --dump の実行（各 Provider の取得、コンソールと dump.txt への出力）
    DumpFormatter.cs                 --dump の出力テキスト整形
    ConsoleAttach.cs                 WinExe から親コンソールへ出力するための AttachConsole 補助
  Models/                            共有モデル（BatteryReading, DeviceState, イベント引数）
  Providers/
    IBatteryProvider.cs              残量取得元のインターフェース（+ --dump 用 IDiagnosticSource）
    PnpBatteryProvider.cs            PnP デバイスプロパティ（CfgMgr32）から残量を取得。主経路
    PnpNodeSelector.cs               デバイスごとに残量を読むノードを選ぶ
    CfgMgrNative.cs                  CfgMgr32 の P/Invoke
    GattBatteryProvider.cs           BLE の GATT Battery Service (0x180F) から残量を取得
    BluetoothConnectionWatcher.cs    DeviceWatcher による接続・切断の監視
    BluetoothAddress.cs              BT アドレスの正規化
    ILogitechBatteryProvider.cs ほか Logitech HID++ 用の枠（v1.1 で実装予定）
  Core/
    DeviceStateManager.cs            定期更新・接続変化時の再取得、Provider 結果の集約、StatesChanged 通知
    ReadingMerger.cs                 複数 Provider の結果の統合
    DeviceFilter.cs                  TargetDevices による絞り込み
  Settings/                          AppSettings と SettingsStore（読み書き・値の補正）
  UI/
    TrayIconManager.cs               デバイスごとの NotifyIcon とメニューの管理
    IconRenderer.cs / IconStyle.cs   アイコン画像の描画と配色
    TooltipFormatter.cs              ツールチップ文字列
  Diagnostics/AppLog.cs              ログ（%AppData%\TaskBarApp\app.log）
tests/TaskBarApp.Tests/              xUnit テスト
```

## 補足: クラシック Bluetooth の残量の所在

クラシック BT（A2DP/HFP）イヤホンの残量は、`BTHENUM\Dev_<アドレス>` のデバイスノードではなく、
HFP（Hands-Free）サービスのノード `BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_...` に
DEVPKEY `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`（残量）と `... 7`（更新時刻）として付きます。
スマートフォン等では `{0000111F-...}`（HFP AG）側に付くこともあります。
PnpBatteryProvider はこれらのノードを探して値を採用し、`--dump` の診断行に `-> adopted <ノード>` として表示します。

## 既知の制約・TODO

- 低残量のトースト通知（しきい値を下回った時に 1 回）は未実装です（TODO）。
- Windows 起動時の自動起動（`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`）は未実装です（TODO）。必要ならスタートアップフォルダに exe のショートカットを置いてください。
- settings.json の変更は再起動で反映されます（即時反映は TODO）。
- Logitech（G PRO SUPERLIGHT 等、Lightspeed レシーバー経由の HID++）の残量取得は v1.1 で対応予定です。
- GATT による取得は BLE 機器で未検証です。
- 残量はデバイスが Windows に報告した値です。切断中は最後に報告された値が残っていることがあります（アイコンは灰色 `--` 表示）。
- プロセスを強制終了した場合、トレイにアイコンが残ることがあります（マウスを乗せると消えます）。
