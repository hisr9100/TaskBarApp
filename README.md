# TaskBarApp

Windows 11 のタスクバー通知領域（システムトレイ）に、Bluetooth イヤホン等や Logitech（Logicool）ワイヤレスマウス等のバッテリー残量を表示する WinForms 常駐アプリです。

- 残量が取れたデバイスごとに 1 つのトレイアイコンを出します。未接続と判定された端末と、残量が取れていない端末は出しません（接続状態が不明でも残量が取れていれば表示します）。切断するとそのアイコンは消えます（以前の灰色 `--` 表示は廃止しました）。
  - アイコンには残量の数字を大きく左上に、`%` を小さく右下に描きます。
  - 緑: 通常 / 赤: 残量がしきい値（`LowBatteryThreshold`）以下
- 表示対象の端末（未接続の端末は対象外）の残量がしきい値以下になると、Windows の通知（Windows 10/11 ではトースト通知）で知らせます。通知は既定ではオフで、設定ウィンドウの「低残量を通知する」でオンにします（例: タイトル「バッテリー残量が少なくなっています」、本文「OpenRun Pro 2 by Shokz の残量が 18% です」）。
  - 通知は端末ごとに 1 回だけです。しきい値より上に回復（充電）すると、再び通知の対象になります。一時的な取得失敗や切断では再通知しません。
  - 起動時にすでにしきい値以下の端末も 1 回通知します。通知済みかどうかはメモリ上だけで管理するため、再起動後もまだ低ければ再度 1 回通知します。
  - しきい値を変更すると、新しいしきい値で判定します。通知のオン/オフは設定（`NotifyLowBattery`、既定オフ）で切り替えます。
- 表示対象が 0 件のときは、アプリアイコンを 1 つだけ出します（ツールチップは「TaskBarApp - 接続中の端末なし」。設定で何も表示しない（`ShowNoDevices: true`）ときは「TaskBarApp - 表示する端末なし（設定で非表示）」）。端末のアイコンを 1 つも作れなかったときも代わりにこのアイコンを出します（ツールチップは「TaskBarApp - アイコンの作成に失敗しました」）。このアイコンからも右クリックメニューを使えます。
- アイコンにマウスを乗せると、デバイス名・残量・更新時刻をツールチップで表示します。
- アイコンを左クリックすると設定ウィンドウを開きます（既に開いていれば前面に出す）。
- 右クリックメニュー: バージョン表示（グレーアウト）／「設定」（設定ウィンドウを開く。既に開いていれば前面に出す）／「終了」
- Logitech のワイヤレスデバイス（LIGHTSPEED / Unifying レシーバー経由、または USB 直結）は、Windows の設定に % が出ない機種でも HID++ 2.0 で直接残量を読みます。G HUB は不要です（起動していても共存します）。設定上のデバイス ID は `LOGI-{レシーバーの PID}-{デバイス番号}`（例 `LOGI-C547-01`）、表示名はデバイスが返す名前です。
- Windows の起動時に自動で起動します（既定オン。設定ウィンドウでオフにできます）。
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

[Releases](https://github.com/hisr9100/TaskBarApp/releases) から `TaskBarApp-vX.Y.Z-win-x64.exe` をダウンロードして、そのまま実行します（.NET ランタイム同梱の単一ファイルなので、.NET のインストールは不要です）。

## バージョンとリリース手順

バージョンはリポジトリ直下の `Directory.Build.props` の `<Version>` で一か所管理しています（右クリックメニューの先頭に表示されます）。

1. `Directory.Build.props` の `<Version>` を上げる（例: `0.1.0` → `0.2.0`）。
2. main に push する。
3. GitHub Actions の Release ワークフローが、テスト → win-x64 単一ファイルの発行 → タグ `v{Version}` と GitHub Release（自動生成のリリースノートと exe 付き）の作成を行います。

同じバージョンのタグが既にある場合は何もしません。Actions 画面から Release ワークフローを手動実行（workflow_dispatch）することもできます。PR と main への push では CI ワークフローがビルドとテストを行います。

## `--dump`（診断出力）

トレイを出さずに、各 Provider（PnP / GATT / Logitech）の取得結果と診断情報（参照したデバイスノード、プロパティ型、CR コード等）を出力して終了します。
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

場所: `%AppData%\TaskBarApp\settings.json`（初回起動時に既定値で作成されます）。

### 設定ウィンドウ

トレイアイコンの左クリック、またはトレイメニューの「設定」で設定ウィンドウを開きます。

- 表示する端末:
  - 「すべての端末を表示（新しく残量が取れた端末も自動で表示）」
  - 「選択した端末だけ表示」: 一覧の端末をチェックで選びます。
- 一覧には、残量が取れたことのある端末が、名前・残量・接続状態つきで並びます。
- 低残量のしきい値、更新間隔、「低残量を通知する」（チェックボックス）も変更できます。
- 「Windows の起動時に自動で起動する」（チェックボックス）: オンにすると `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` に今の exe のパスを登録し、オフにすると登録を消します（管理者権限は不要）。
- **OK** で settings.json に保存し、トレイへ即時反映します（更新間隔・低残量の通知も含め、再起動は不要です）。**キャンセル** で変更を破棄します。
- 新しくチェックした端末は、コロン区切りの BT アドレス（例: `00:11:22:AA:BB:CC`）で保存されます。一覧に出ていない既存の指定（表示名や、今回残量が取れていない端末のアドレス）は保持されます。
- 端末の選択（表示モードとチェック）を変更しなかった場合は、OK を押しても `TargetDevices` / `ShowNoDevices` は元のまま保存されます（しきい値・更新間隔・低残量の通知だけ反映）。一覧が空のときや、指定した端末がまだ一覧に出ていないときも同様です。いったん変更して元の状態に戻した場合も、変更なしとして扱います。
- 「選択した端末だけ表示」で、開いたときから選択を変更したうえで一覧のチェックが 0 件の状態で OK を押すと、`ShowNoDevices: true` で保存されます（デバイスのアイコンを何も出さず、アプリアイコンだけになります）。このとき一覧に出ていない既存の指定は `TargetDevices` に保持されますが、表示はされません。あとで 1 台以上チェックして OK を押すと、保持された指定とチェックした端末が表示対象になります。
- 設定ウィンドウを開いている間は端末一覧は更新されません（開き直すと最新になります）。
- 未接続の端末はトレイに表示されません（一覧には出ます）。

### settings.json を直接編集する場合

settings.json を手で編集した内容は、アプリの再起動後に反映されます。
なお、設定ウィンドウで OK を押すと、ファイルはウィンドウの内容で上書きされます。settings.json が壊れていて既定値で起動している場合も、OK を押すと既定値をもとにしたウィンドウの内容で上書きされます。

```json
{
  "TargetDevices": [ "00:11:22:AA:BB:CC", "EarFun Free 2" ],
  "ShowNoDevices": false,
  "LowBatteryThreshold": 20,
  "NotifyLowBattery": false,
  "RefreshIntervalSeconds": 60,
  "EnableGattFallback": true,
  "StartWithWindows": true
}
```

| 項目 | 既定値 | 説明 |
| --- | --- | --- |
| `TargetDevices` | `[]` | 表示するデバイス。BT アドレス（`:` / `-` 区切りの有無・大文字小文字は不問）または表示名の完全一致（大文字小文字は不問）。`[]`・項目の欠落・`null` のときは、残量が取れた全デバイスを表示します（従来どおり）。 |
| `ShowNoDevices` | `false` | `true` なら `TargetDevices` に関係なくデバイスのアイコンを何も表示しません。設定ウィンドウで端末の選択を変更し、「選択した端末だけ表示」でチェックが 0 件の状態で OK を押すと `true` で保存されます（`TargetDevices` に一覧にない指定があれば保持されます）。 |
| `LowBatteryThreshold` | `20` | この値（%）以下でアイコンを赤くします。低残量の通知の基準にもなります。0〜100 に補正されます。 |
| `NotifyLowBattery` | `false` | `true` なら、表示対象の端末の残量がしきい値以下になったとき、端末ごとに 1 回 Windows の通知を出します。項目が無い場合は `false`（通知しない）として扱います。 |
| `RefreshIntervalSeconds` | `60` | 定期更新の間隔（秒）。10 未満は 10 に補正されます。設定ウィンドウで変更した場合は再起動なしで反映されます。 |
| `EnableGattFallback` | `true` | PnP で残量が取れない BLE デバイスに、GATT Battery Service での取得を試みます。 |
| `StartWithWindows` | `true` | `true` なら Windows の起動時に自動で起動します（`HKCU\...\Run` の値 `TaskBarApp` に exe のパスを登録）。アプリは起動のたびにこの設定に合わせて登録し直すので、exe を移動・置き換えた場合も、一度その exe を起動すれば登録先が新しい場所に変わります。項目が無い場合は `true` として扱います。 |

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
    LogitechBatteryProvider.cs       Logitech デバイスの残量を HID++ 2.0（0x1004 Unified Battery / 0x1000）で取得
    Logitech/                        HID の列挙・オープン（HidNative）、HID++ の組み立てと解析（HidPlusPlus）、送受信（HidPlusPlusChannel）
  Core/
    DeviceStateManager.cs            定期更新・接続変化時の再取得、Provider 結果の集約、StatesChanged 通知
    ReadingMerger.cs                 複数 Provider の結果の統合
    DeviceFilter.cs                  TargetDevices による絞り込み
    TargetSelection.cs               設定ウィンドウの選択ロジック
    LowBatteryTracker.cs             低残量通知の判定
  Settings/                          AppSettings と SettingsStore（読み書き・値の補正）
  UI/
    TrayIconManager.cs               デバイスごとの NotifyIcon とメニューの管理
    IconRenderer.cs / IconStyle.cs   アイコン画像の描画と配色
    TooltipFormatter.cs              ツールチップ文字列
    SettingsForm.cs                  設定ウィンドウ
    AppIcon.cs                       アプリアイコン（埋め込みリソース）の読み込み
  Resources/app.ico                  アプリアイコン（exe アイコンと埋め込みリソース）
  Diagnostics/AppLog.cs              ログ（%AppData%\TaskBarApp\app.log）
tests/TaskBarApp.Tests/              xUnit テスト
assets/icon/                         アプリアイコンの生成スクリプト（build-icon.py）とプレビュー画像
```

## アプリアイコン

アプリアイコンは `assets\icon\build-icon.py` で生成しています。リポジトリのルートで次を実行すると再生成できます（Python 3 と Pillow が必要）。

```
py assets\icon\build-icon.py
```

出力:

- `src\TaskBarApp\Resources\app.ico`（16/20/24/32/40/48/64/256px のマルチサイズ）
- `assets\icon\app-icon-256.png`（プレビュー）

`app.ico` は `TaskBarApp.csproj` の `ApplicationIcon`（exe のアイコン）と `EmbeddedResource`（実行時に `UI/AppIcon.cs` で読み込み、表示対象 0 件のトレイアイコン等に使用）で exe に埋め込まれます。
デザインの詳細は [assets/icon/README.md](assets/icon/README.md) を参照してください。

## 補足: クラシック Bluetooth の残量の所在

クラシック BT（A2DP/HFP）イヤホンの残量は、`BTHENUM\Dev_<アドレス>` のデバイスノードではなく、
HFP（Hands-Free）サービスのノード `BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_...` に
DEVPKEY `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`（残量）と `... 7`（更新時刻）として付きます。
スマートフォン等では `{0000111F-...}`（HFP AG）側に付くこともあります。
PnpBatteryProvider はこれらのノードを探して値を採用し、`--dump` の診断行に `-> adopted <ノード>` として表示します。

## 既知の制約・TODO

- settings.json を手で編集した場合は再起動が必要です。
- Windows の通知設定や集中モード（応答不可）によっては、低残量の通知が表示されない場合があります。
- 設定ウィンドウの端末一覧に出るのは、残量が取れたことのある端末だけです。それ以外の端末を指定したい場合は settings.json に直接書いてください。
- Logitech の残量は Unified Battery (0x1004) と Battery Level Status (0x1000) に対応しています。電圧だけを返す古い機種（0x1001 のみ）は未対応です。マウスが電源オフ・スリープでレシーバーに応答しないときは未接続扱いになり、アイコンは消えます（次回の更新で応答すれば再表示）。
- GATT による取得は BLE 機器で未検証です。
- 残量はデバイスが Windows に報告した値です。アイコンを出すのは残量が取れていて未接続と判定されていないデバイスだけで、切断したデバイスのアイコンは消えます。
- プロセスを強制終了した場合、トレイにアイコンが残ることがあります（マウスを乗せると消えます）。
- トレイから出してタスクバーに常に表示（ピン留め）したアイコンは、アプリの再起動や端末の再接続後もピン留めのままです（端末ごとにアイコンの識別子を固定しています）。ただし Windows はこの設定を exe の場所ごとに覚えるため、exe を別の場所に置き換えた場合は一度だけピン留めし直してください。
