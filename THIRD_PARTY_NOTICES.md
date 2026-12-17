# 操作ガイドのスクリーンショット

操作画面の撮影には、ぷらすわんの[ミルフィ Milfy](https://booth.pm/ja/items/6571299)の標準プレハブを使用しました。回転の修正例ではシーン上のコピーを一時的に回転させています。アバターのモデル、テクスチャ、その他のアセットは配布物に含みません。円形メニューの画像は [Gesture Manager 3.9.9（BlackStartx）](https://github.com/BlackStartx/VRC-Gesture-Manager) を接続して撮影しています。

# プレビュー用モーションの出典

`Editor/Lab/Motions/` のうち、以下のクリップには [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) の素材を使用しました。ツール本体と通常ジャンプ用の `Studio_fall_short.anim` は本プロジェクトの MIT ライセンスに従います。

## Quaternius

[Universal Animation Library](https://quaternius.com/packs/universalanimationlibrary.html) の [Standard 版](https://quaternius.itch.io/universal-animation-library) を使用しました。ファイルは `Unity/UAL1_Standard.fbx` です。

| 元のモーション | 使用箇所 |
| --- | --- |
| Walk_Loop | 前後・左右・斜めの歩行、後退時の走行 |
| Jog_Fwd_Loop、Sprint_Loop | 前方・横・斜め前の走行、ダッシュ |
| Idle_Loop、Crouch_Idle_Loop、Crouch_Fwd_Loop | 立ち、しゃがみ、しゃがみ移動 |
| Jump_Loop、Jump_Land | 長い落下、着地 |

## Kay Lousberg

[KayKit Character Animations](https://kaylousberg.itch.io/kaykit-character-animations) の Free 1.1 から `Rig_Medium_MovementAdvanced.fbx` の `Crawling` を使用しました。伏せ移動には再生方向を調整したもの、伏せ待機にはその静止姿勢を使用しています。

## 加工と取得元

Unity 2022.3 で Humanoid として取り込み、体の動きに必要なカーブだけを切り出しました。進行方向、再生時間、ループの位相、体の向きと揺れ幅をプレビュー向けに調整しています。後退用には歩行を逆再生し、左右の切り替えはアバターの Base コントローラーに任せています。元のモデル、テクスチャ、FBX は配布物に含みません。

取得には [Ludots-Assets の CC0 アーカイブ](https://github.com/MightyBubble/Ludots-Assets/tree/fab331eff1cb9c552c60399ea10186ef675cd460/animations) を利用し、各 ZIP 内の `License.txt` と SHA-256 を確認しました。

| ファイル | SHA-256 |
| --- | --- |
| Quaternius-Universal-Animation-Library-Standard.zip | `cc73fc4e495b82958207316596317a3f40b9fa38065bde1027937452da537724` |
| KayKit-Character-Animations-Free-1.1.zip | `65882f31f905ad2e953819648a59287cdeab8f623908d5ef701971d3758be20f` |
