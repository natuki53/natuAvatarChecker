<h1 id="natuavatarchecker">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://natuki53.github.io/natuAvatarChecker/assets/brand/natuAvatarChecker-white.svg">
    <img width="4738" height="469" src="https://natuki53.github.io/natuAvatarChecker/assets/brand/natuAvatarChecker-black.svg" alt="natuAvatarChecker">
  </picture>
</h1>

natuAvatarChecker は、VRChat アバターをアップロードする前に、Unity で設定や負荷、見た目を確認できるツールです。衣装を着せた後の動きや、暗いワールドで顔がどう見えるかも試せます。

<div class="actions">
  <a href="https://natuki53.github.io/vpm/">VCC / ALCOM に追加</a>
  <a href="#検査する">最初の検査へ</a>
  <a href="https://github.com/natuki53/natuAvatarChecker/releases/latest">ZIP をダウンロード</a>
</div>

> **v0.1.0 をお使いの方へ**
>
> このガイドは v0.2.0 の画面で説明しています。v0.1.0 では **パフォーマンス** は **負荷**、**ライティング** は **照明** と表示され、ビルド容量は **負荷** タブで確認できます。
>
> 指摘一覧の絞り込みの自動解除、セーフティの色調補正や画像設定の警告、Unity プレビュー終了時のアバター欄の復元、PC / Quest 比較、白飛び・黒つぶれの検出箇所の表示は v0.2.0 で追加した機能です。VCC または ALCOM で更新すると利用できます。

## インストール

VRChat SDK - Avatars が入ったプロジェクトを用意してください。すでに natuki53 のリポジトリを登録している場合は、手順 2 から始められます。

1. [配布ページ](https://natuki53.github.io/vpm/) で **VCC / ALCOM に追加** を押します。アプリに表示されたリポジトリ名が **natuki53** であることを確認して追加します。
2. 使いたいプロジェクトの管理画面を開きます。VCC では **Manage Project**、ALCOM では **管理** を選びます。
3. **natuAvatarChecker** を検索し、パッケージ名の横の **＋** を押します。ALCOM では変更内容を確認し、**適用** を押します。
4. Unity を開き、上部メニューの **Tools** に **natuAvatarChecker** があれば導入完了です。

<figure class="registration">
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/registration.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/registration.png" width="1515" height="326" alt="配布ページの「VCC / ALCOM に追加」ボタンとリポジトリ URL"></a>
  <figcaption>リポジトリの登録は最初の 1 回だけです。パッケージはプロジェクトごとに追加します。</figcaption>
</figure>

### ボタンでアプリが開かないとき

次の URL をコピーして、VCC なら **Settings → Packages → Add Repository**、ALCOM なら **パッケージ＆テンプレート → VPMリポジトリを追加** に貼り付けます。

```text
https://natuki53.github.io/vpm/index.json
```

### ZIP から導入する場合

[GitHub Releases](https://github.com/natuki53/natuAvatarChecker/releases/latest) の **com.natuki.natuavatarchecker-バージョン番号.zip** をプロジェクトの外に展開します。Unity で **Window → Package Manager → ＋ → Add package from disk…** を開き、展開先の **package.json** を選びます。Unity がこの場所を参照するため、展開したフォルダーは残してください。

同じプロジェクトで VPM と ZIP の両方から導入すると重複します。導入方法はどちらか一方を選んでください。

## 動作環境

画面例では、ぷらすわんの[ミルフィ（Milfy）](https://booth.pm/ja/items/6571299)を標準衣装のまま使っています。画像を押すと原寸で開きます。

撮影環境は Unity 2022.3.22f1、VRChat SDK - Base / Avatars 3.10.7、lilToon 2.3.4 です。NDMF を入れていない検証用プロジェクトで、ビルド前の状態を検査しました。検査結果は導入したツールやアバターの設定によって変わります。

Windows 11 で動作確認しています。NDMF 1.15.3 と Gesture Manager 3.9.9 との連携も確認しています。どちらも任意です。

Apple シリコン搭載の Mac（macOS 27.2.1）でも動作確認済みです。Unity 2022.3.22f1 で、アバターの検査、撮影、Play モードでのプレビュー、ビルド容量の計測を確認しました。

## 検査する

1. Unity で **Tools → natuAvatarChecker → 検査ウィンドウを開く** を選びます。
2. Hierarchy からアバターの一番上のオブジェクトを **アバター** 欄にドラッグします。Project 内のプレハブや、欄の右端の丸いボタンからも選べます。
3. **検査対象** に表示された PC / Quest を確認します。違う場合は、ここで切り替えてください。
4. **検査する** を押します。撮影が終わると、[判定と指摘の件数](#結果を読む)が表示されます。

<figure>
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/check.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/check.png" width="990" height="243" alt="アバター欄に Milfy を指定し、検査設定を開いた状態"></a>
  <figcaption>検査対象は「自動 / PC」です。かっこ内に判定の根拠が表示されます。左下の「検査する」を押します。</figcaption>
</figure>

**検査設定** を開くと、NDMF の処理を適用したコピーを検査するか、照明やセーフティの画像を撮るかを選べます。まず見た目まで確認したい場合は、撮影のチェックを両方とも入れておきます。NDMF がない場合はビルド前の構成で検査します。

> Hierarchy でアバターを右クリックし、**natuAvatarChecker で検査** を選ぶと、対象を指定した状態でウィンドウを開けます。

## PC と Quest の選び方

検査は一度に一つの環境を対象にします。**自動** の横に判定結果と根拠が出ます。必要なら **PC** または **Quest** を指定してください。検査対象の切り替えで SDK や Unity の設定は変更されません。

自動判定では次の順に確認します。

1. 同じシーン内の SDK のプラットフォーム別設定で、指定したアバターが一方だけの差し替え先になっているか。
2. VRChat SDK の Builder で Windows または Android が一方だけ選ばれているか。Windows は PC、Android は Quest の基準で検査します。
3. Builder の選択が複数または未設定なら、アバター名の PC、Quest、Android などの明示的な区切りを確認します。
4. 判断できない場合は Unity の現在のビルドターゲットを使います。

[SDK 3.7.6 以降の複数プラットフォーム公開](https://creators.vrchat.com/releases/release-3-7-6/)に対応するため、Unity のビルドターゲットと Builder の指定は区別します。検査に使うのはドラッグしたアバターです。別のプラットフォーム用のモデルや Android ビルドでだけ生成される構成は、自動では置き換わりません。

### PC と Quest の比較

**検査設定** の **PC / Quest 比較先** にもう一方のアバターを指定して再検査します。同期対象の位置・型・Synced の不一致、Humanoid の頭・両手・両足・腰の階層とルートボーンの回転・スケールの差を確認します。同じ同期位置の名前だけが異なる場合は情報として表示します。

両方のアバターを現在の Unity ビルドターゲットで順番に処理します。Android ビルド時だけの変換や通信の実機検証は行いません。比較先を空にすると単体検査に戻ります。検査対象に Quest を選ぶと、その環境で使えない Light、AudioSource、Cloth、Camera を情報として表示します。

## 結果を読む

**概要** の左上に判定、右上に選択中の環境のパフォーマンスランクが表示されます。最初にエラーと警告の件数を見て、下の **分類ごとの結果** から調べたい行を押してください。

<figure>
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/overview.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/overview.png" width="990" height="906" alt="概要に「要確認」、エラー 0 件、警告 4 件、PC のランク Very Poor と表示された例"></a>
  <figcaption>「環境」が 1 件、「パフォーマンス」が 1 件、「ライティング」が 2 件です。分類の下にはビルド容量が表示されます。</figcaption>
</figure>

| 判定 | 次に見るところ |
| --- | --- |
| 要修正 | **指摘一覧** でエラーを確認します。まずは検査やアップロードを妨げる設定を直します。 |
| 要確認 | 警告の **確認方法** を読み、意図した設定かどうかを判断します。 |
| OK | エラーと警告はありません。照明や動きは画像やプレビューで確認してください。 |

この例の「環境」の警告は、撮影用のプロジェクトを VCC で管理していないために出ています。アバターの修正が必要かどうかは、件数だけで判断せず、指摘ごとの **確認方法** を読んでください。

### 指摘を確認して直す

**概要** から分類を押すと、その分類の指摘だけが開きます。**指摘一覧** タブを直接押したときや再検査したときは、分類が **すべての分類** に戻り、検索欄も空になります。

ここでは修正の流れを試すため、シーン上のミルフィのコピーを Y 軸に 15 度回し、もう一度検査しました。**基本設定** を開いて検索欄に「回転」と入力すると、該当する警告だけを確認できます。

<figure>
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/issues.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/issues.png" width="990" height="605" alt="基本設定で「回転」を検索してルートの警告を表示。回転の行には「対象を選択」と「変更内容を確認…」がある"></a>
  <figcaption>回転の変更前は (0, 15, 0)、変更後は (0, 0, 0) です。対象の名前と値を確認します。</figcaption>
</figure>

1. **対象を選択** を押し、Inspector で対象と **Transform → Rotation** の値を確認します。
2. 回転を戻す場合は **変更内容を確認…** を押します。シーン名とアバター名を確かめて **変更して再検査** を選びます。
3. 検査が終わったら、修正した警告が消えたかを確認します。変更を残すときはシーンを保存します。取り消すには Unity の **Edit → Undo** を使います。

<figure>
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/recheck.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/recheck.png" width="990" height="905" alt="再検査で「すべての分類」に戻り、警告が 4 件になった指摘一覧"></a>
  <figcaption>警告は 5 件から 4 件に戻りました。回転の指摘が消え、環境やライティングの指摘が再び表示されています。</figcaption>
</figure>

修正を支援するのはシーン上のアバターのルート回転と EditorOnly タグです。ほかの指摘は **確認方法** を読んで手動で直し、**再検査** を押します。たとえば視点位置なら、Avatar Descriptor の **View → Edit** で両目の位置とのずれを確認します。

<span id="負荷の内訳を調べる"></span>

### 改変後の確認

| 困ったとき | 確認するところ |
| --- | --- |
| メニューから衣装を切り替えられない | 指摘一覧の Expression に、存在しないパラメーターを参照する項目の場所と名前を表示します。Puppet で使用中の軸に Bool を指定していないかも確認します。1 ページは 8 項目までです。サブメニューが深いだけではエラーにしません。 |
| 指摘された軸がメニューに見当たらない | Puppet から Toggle などに変更すると、非表示になった軸に旧名が残ることがあります。SDK はその名前も検査します。一度元の種類に戻し、不要な参照を消してから種類を変更してください。 |
| 他の人に切り替えが伝わらない、再入室で戻る | 概要の「環境と指標」でメニューの項目ごとに Synced（他の人との同期）と Saved（設定の保持）を確認します。どちらもオフが正しい用途があります。 |
| 髪や小物が揺れない | PhysBone の Endpoint Position、子の分岐、Ignore Transforms、同じボーンへの重複設定を確認します。アニメーションが同じボーンを動かす場合は Is Animated も確認します。 |
| 触れても反応しない | Contact Receiver の受信許可、空のタグ、同じアバターの Sender との大文字小文字の差、Proximity の出力先を確認します。他のアバターやワールドにしか送信元がない場合もあります。 |
| 衣装が追従しない、カメラを近づけると消える | 元の MA Merge Armature の統合先、MA Blendshape Sync の参照・多段同期を調べます。表示中の衣装は初期姿勢で Bounds から頂点がはみ出していないかも確認します。すべてのポーズでの表示を保証する検査ではありません。 |
| 顔と服の明るさが合わない | MA 適用後の Anchor Override と Light Probes を確認します。「環境と指標」で lilToon の明るさの上下限、As Unlit、影の使用設定を比較できます。値が違うだけでは警告しません。 |
| アップロード時に Streaming Mip Maps のエラーが出る | マテリアルの指摘から対象画像を選びます。Mip Map が有効で Streaming がオフの場合と、Mip Map 自体がオフの場合を区別します。 |
| 表情を戻しても口や目が動かない | アニメーターの指摘と「環境と指標」で、Tracking Control を Animation にするステートと Tracking に戻すステートを確認します。実際の遷移経路や再生順序までは判定しません。 |
| アニメーションや小物が動かない | 改名・移動による参照切れ、Direct Blend Tree の Write Defaults、Gesture と FX のマスク、Constraint の参照先を切り替えるカーブなどを確認します。SDK や MA の処理用の参照と、パスが `dummy` の参照は除外します。別衣装用のクリップなど、意図したものは変更不要です。 |

### パフォーマンスの内訳を調べる

**パフォーマンス** タブで、ランクの低い項目から確認します。項目名を押すと、その環境でのランク別の上限が開きます。**Poor・Very Poor のみ** をオンにすると、負荷の高い項目に絞れます。

<figure>
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/performance.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/performance.png" width="990" height="1130" alt="パフォーマンスタブでポリゴン数を開き、実測値とランク別の上限を表示した例"></a>
  <figcaption>「ポリゴン数」を開いた例です。右上の「Poor・Very Poor のみ」の横に、該当する項目数が表示されます。</figcaption>
</figure>

この検査では **ポリゴン数** が 163,670、**Skinned Mesh** が 30、**PhysBone** が 40 で、いずれも Very Poor です。ポリゴン数を減らした後も総合ランクが変わらない場合は、ほかに Very Poor のままの項目がないか確認しましょう。

Very Poor の警告は総合ランクに対して一度だけ表示されます。SDK の動作上限を超えた場合は別にエラーが出ます。

### ダウンロードと展開後の容量

**概要** と **パフォーマンス** の **ビルド容量** に、前回のビルド結果と SDK の上限を表示します。ダウンロード容量は圧縮されたアバターのファイルサイズ、展開後の容量はアセットバンドルの圧縮を解除したサイズです。テクスチャメモリとは異なります。

初期設定では、[VRChat SDK の容量上限](https://creators.vrchat.com/avatars/avatar-size-limits/) の 75% を超えると警告、上限を超えるとエラーを表示します。ちょうど 75% では警告は出ません。

| 対象 | 容量 | 警告値（初期設定） | SDK 上限 |
| --- | --- | ---: | ---: |
| PC | ダウンロード | 150 MB | 200 MB |
| PC | 展開後 | 375 MB | 500 MB |
| Quest（Android） | ダウンロード | 7.5 MB | 10 MB |
| Quest（Android） | 展開後 | 30 MB | 40 MB |

1. シーン上のアバターを検査して **概要** または **パフォーマンス** を開きます。
2. **ビルドして計測** を押し、対象とビルド先を確認します。ローカルでビルドします。公開やアップロードは行いません。SDK が Blueprint ID を設定する場合があります。
3. ビルド後の日時と値を確認します。アバターや設定を変えた場合は再度ビルドしてください。

計測値はアバターとビルド先ごとに Unity のセッション中だけ保持します。SDK のビルド成功時に取得できなかった値は「未計測」です。**Build & Test** でビルドに成功しても、容量が上限を超えていれば検査ではエラーを表示します。

<span id="照明とセーフティ"></span>

## ライティングとセーフティ

### 明るさの違いを比べる

**ライティング** タブで、最初に **標準** の画像を押して顔や衣装の色を確認します。次に **明るすぎ** で白い部分の模様が消えていないか、**暗い** や **逆光** で顔の輪郭や表情が見えるかを比べます。

<figure>
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/lighting.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/lighting.png" width="990" height="1292" alt="標準、明るすぎ、暗い、ライトなし、逆光、夕暮れ、カラーライト、影の中の撮影結果"></a>
  <figcaption>この画像は光量比較の導入前の例です。「標準」と「明るすぎ」で白飛びが 20% と表示されています。光量比較を使うと、同じアバターでも数値や警告が変わります。</figcaption>
</figure>

初期設定では白飛びの警告しきい値が **標準** で 10%、**明るすぎ** で 25% なので、同じ割合でも判定が変わります。画像を拡大して、白い服のしわやリボンの境目が見えるかを確認してみましょう。

左右の袖や顔の陰影をさらに見比べたいときは、[Unity プレビュー](#unity-プレビュー)で構図を固定して照明を切り替えます。

### 白飛びと黒つぶれの見方

**ライティング** の **検出箇所を表示** をオンにすると、白飛びの候補は赤、黒つぶれの候補は水色で表示されます。画像をクリックすると拡大できます。検出箇所がないときは切り替えが無効になります。レポートにも元画像を残し、候補がある条件だけ「検出画像」を追加します。

白に近い部分は光量を 1/4 に、黒に近い部分は 4 倍にして、同じカメラ・同じ光の向きで撮影し直します。周囲 5 × 5 画素を比べ、通常の撮影でほぼ平坦になり、比較画像では模様や陰影が見える部分を数えます。割合の分母はアバターの不透明な部分です。背景や半透明の縁は除きます。もともと無地の白や黒、明暗が変わっても模様の残る部分は、それだけでは警告されません。

「ライトなし」は比較する光源がないため、明るさだけを確認します。発光やシェーダーの制限で光量を変えても模様が戻らない場合や、非常に細い部分は検出できないことがあります。表示は撮影した姿勢での目安です。

### シェーダーがブロックされたとき

**セーフティ** タブで照明を選ぶと、左に通常時、右にシェーダーがブロックされたときの予測が表示されます。肌や衣装の色、透ける部分、柄の有無を同じ位置で見比べます。

<figure>
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/safety.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/safety.png" width="990" height="1341" alt="セーフティで標準照明を選び、通常とセーフティの予測を左右に表示"></a>
  <figcaption>衣装の「Costume」は簡易表示になると予測されています。下の一覧で置き換え先を確認できます。</figcaption>
</figure>

予測画像は実際の VRChat の表示と異なる場合があります。右の画像しか出ないときは、**検査設定** で **8 種類の照明で撮影** と **セーフティを8種類の照明で撮影** を両方オンにして再検査してください。

### セーフティの警告を読む

この画面の画像は、見た目を確認するためのものです。警告は、検査用コピーの初期状態で表示されているマテリアルの設定から判定します。明るさや左右の色の差で決まるわけではなく、撮影をオフにしても設定の検査は行われます。

- **lilToon の色調補正が外れる**　メインテクスチャの色相・彩度・明度・ガンマ補正やグラデーションマップが置き換え先で再現されない場合に警告します。補正後の色を残したい場合は、マテリアルを複製して[メインカラーの焼き込み](https://lilxyzw.github.io/lilToon/ja_JP/color/maincolor.html)で別名保存します。出力した画像が **_MainTex** に入り、補正が初期値に戻ったことを確認してください。
- **メインカラー 2nd / 3rd の絵柄が消える**　静止画を重ねていて、置き換え先が使う **_MainTex** が空の場合は警告が出ます。ベース画像があり、その上に柄やマスクを重ねている場合は「情報」として表示されます。着せ替え用の柄を焼き込むと常に表示されるため、残したい柄だけを選んでください。

## レポートを保存する

検査後に右上の **レポートを保存** を押し、出力先を選びます。文章と撮影結果をまとめて読みたいときは **report.md**、テキストだけなら **report.txt** を開きます。ほかのツールで集計する場合は **report.json** を使います。

撮影画像は **images** フォルダーに保存されます。画像付きのレポートを移動するときは、このフォルダーも一緒に移動してください。共有前に、アバター名、アセットのパス、画像、導入ツールの情報を確認しましょう。

<span id="撮影ステージ"></span>

## Unity プレビュー

1. 元のシーンを保存し、検査ウィンドウの **アバター** 欄に確認したいアバターを指定します。
2. **検査する** と **Build & Test** の間にある **Unity プレビュー** を押します。Unity が Play モードに入り、「撮影ステージ」と表示された画面にアバターのコピーが現れます。
3. **全身** を選んで **WASD 移動** をオンにし、操作パネルをクリックしてから **W** で歩きます。**C** でしゃがみ、もう一度 **C** を押して立ち上がると、裾や袖が体にめり込まないか確認できます。
4. 確認が終わったら **ステージを終了** を押します。元のシーンに戻り、**アバター** 欄にプレビュー前のアバターが再び表示されます。Scene ビューの注視点、回転、ズーム、投影方式、2D 設定も元に戻ります。

<figure class="gesture">
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/gesture.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/gesture.png" width="1374" height="1200" alt="標準衣装のミルフィと、右側に表示された Gesture Manager の円形メニュー"></a>
  <figcaption>Gesture Manager 3.9.9 を導入した例です。円形メニュー右上の緑色のアイコンが「Expressions」です。</figcaption>
</figure>

<span id="衣装やギミックを動かす"></span>

### Gesture Manager でギミックを試す

1. [Gesture Manager](https://github.com/BlackStartx/VRC-Gesture-Manager) をアバターと同じプロジェクトに導入し、**Unity プレビュー** を開きます。シーンに Gesture Manager を置いておく必要はありません。
2. 円形メニューの **Expressions** を選びます。ウィンドウが広いときは映像の右側、狭いときは映像の下に円形メニューが表示されます。
3. 試したい項目を選びます。ミルフィの例では **Costume Menu** から衣装、**Face Menu** から顔の設定を確認できます。前のメニューに戻るには **Back** を選びます。

<figure class="gesture">
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/expressions.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/expressions.png" width="1374" height="1200" alt="Expressions を開くと、円形メニューに Costume Menu、Hair Menu、Face Menu などが表示される"></a>
  <figcaption>ミルフィの Expressions メニュー。項目名や配置はアバターによって変わります。</figcaption>
</figure>

**接続待ち** と表示されている間は円形メニューを操作できません。表示が変わらないときは、いったんプレビューを終了し、同じプロジェクトに Gesture Manager が入っているか確認してください。

シーンに Gesture Manager が配置済みの場合、検査対象を指定した有効なものが 1 つだけなら設定を引き継ぎます。未指定のものが 1 つだけの場合も使用します。元のオブジェクトや別のアバターの設定は変更しません。

### Gesture Manager を使わない場合

単体でも移動や手のジェスチャーを試せます。映像の下にある **左手** と **右手** で手の形を変えたり、**ギミックのパラメーター** を開いて値を変えたりします。

<figure>
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/play.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/play.png" width="990" height="1301" alt="Unity プレビューで待機中のミルフィ。下部に WASD 移動、左右の手、ギミックのパラメーターが並ぶ"></a>
  <figcaption>単体でのプレビューです。下部の「両手をニュートラルに戻す」で左右の手をまとめて戻せます。</figcaption>
</figure>

### 編集モードで照明を試す

照明やカメラだけを調整したいときは、**ライティング → 撮影ステージ → 編集モード** を選びます。**表情** で顔に寄り、**照明プリセット** の **標準** と **逆光** を切り替えると、顔の陰影を同じ構図で比べられます。見失ったら **F** で視点を戻してください。

<figure>
  <a href="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/studio.png"><img loading="lazy" src="https://natuki53.github.io/natuAvatarChecker/assets/screenshots/studio.png" width="990" height="956" alt="編集モードの撮影ステージ。映像の下に構図、照明プリセット、ライトの調整欄、ステージを終了ボタンが並ぶ"></a>
  <figcaption>「全身」と「標準」を選んだ状態です。画質は映像の右下にある歯車から変更できます。</figcaption>
</figure>

### カメラと画質

| 映像上の操作 | 動作 |
| --- | --- |
| ホイール回転、Alt ＋右ドラッグ | ズーム |
| 中ドラッグ | 平行移動 |
| Alt ＋左ドラッグ | 注視点の周りを回転 |
| 右ドラッグ | その場で見回す |
| 右ボタンを押しながら WASD、Q / E | カメラを前後左右、上下に移動。Shift で加速 |
| F または右上の倍率ボタン | 選択中の構図に視点を戻す |
| 映像の下端をドラッグ | 表示の高さを調整。ダブルクリックで自動サイズに戻す |

映像右下の歯車でアンチエイリアス、描画解像度、更新頻度を変更できます。初期値は 4x MSAA、125%、**自動（Unity に追従）** です。利用できる MSAA は GPU により異なり、描画サイズは最大 3840 × 2160 です。Unity 全体の画質設定には影響しません。

Play 中にアバターを選択すると、Inspector や Scene ビューの更新で動作が重くなる場合があります。Unity プレビューでは Play 開始時にコピーを自動選択しません。手動選択した後に動作が重くなったら、Hierarchy の空白をクリックして選択を解除してください。

自動では Play 中に Unity のフレームに合わせてプレビューを更新します。編集モードと一時停止中の上限は 60 FPS です。負荷を抑えるには 15 / 24 / 30 / 60 FPS から上限を選べます。以前の設定が残っている場合は、歯車の **更新頻度** で **自動（Unity に追従）** を選んでください。

### アバター操作

Scene ビューまたはプレビューの操作パネルを選択してから操作します。

| キー | 動作 |
| --- | --- |
| W / A / S / D | アバター基準で前後左右に移動 |
| Shift | 走行。横移動の速度は変わりません |
| Q / E | 旋回 |
| Space | ジャンプ |
| C / Z | しゃがみ・伏せ。もう一度押すと立つ |

照明を切り替えると床や壁にも反映されます。各項目の右端の矢印でその値だけを戻せます。**照明をリセット** は選択中のプリセットの全項目を戻します。**鏡表示** は初期状態でオフです。

### ロコモーション

[VRChat の標準設定](https://creators.vrchat.com/worlds/udon/players/player-forces/)を参考に、歩行 2 m/s、走行 4 m/s、横移動 2 m/s、ジャンプは VRCWorld の初期値 3 に設定しています。実際の値はワールドによって変わります。

**Base** の横に、使用中のコントローラー名と、[Base レイヤー](https://creators.vrchat.com/avatars/playable-layers/)の先頭レイヤーで最も重みが大きいクリップを表示します。独自のコントローラーでも、[移動パラメーター](https://creators.vrchat.com/avatars/animator-parameters/)に応じて待機時と歩行時で異なる種類のクリップが選ばれることがあります。他のレイヤーのポーズや、VRChat で保存したパラメーターによっても見た目は変わります。

- **実クリップ** はアバターのモーションをそのまま使っています。
- **代替・内蔵** は SDK の静止した移動用プロキシを、プレビュー中だけ同梱の Humanoid クリップに置き換えたものです。歩行や走行、姿勢の切り替えで衣装がどのように動くか確認できます。
- **代替・登録** は **Preferences > natuAvatarChecker > プレビュー用モーション** で動作を選んで指定した Humanoid クリップです。クリップを空にすると内蔵の動きに戻ります。
- **SDK プロキシ** は置き換え前の状態です。**代替モーションを使用** をオフにすると、移動中も足が動かない場合があります。

## VRChat 本体で確認する

VRChat は [SDK のプロキシを内蔵モーションに置き換えます](https://creators.vrchat.com/avatars/#proxy-animations)。プレビューの代替モーションはアップロードに含まれません。正確な足運びやトラッキング、IK は次の手順で確認してください。

1. プレビュー中なら **ステージを終了** を押します。検査欄に元のアバターが戻ったことを確認し、Hierarchy で同じアバターを選びます。
2. **VRChat SDK > Show Control Panel > Builder** で対象のアバターとプラットフォームを確認します。
3. 検査ウィンドウの **Build & Test** を押します。SDK が準備中または別のアバターを選択していた場合は、Builder を確認して再実行します。
4. SDK のローカルビルド完了後、VRChat のアバターメニューでテスト用アバターに切り替えて確認します。

検査対象の選択は SDK のビルド先を変更しません。**Build & Test** は SDK のローカルテストです。SDK が Blueprint ID を設定する場合があります。公開やアップロードは行いません。

## 言語と警告の設定

**Edit > Preferences > natuAvatarChecker** を開きます。検査ウィンドウ右上のメニューにある **設定…** からも開けます。設定はプロジェクトごとに自分の **UserSettings** に保存されます。

- **言語** で日本語と英語を選びます。検査済みの結果を新しい言語で読むには再検査してください。
- **警告の扱い** では分類ごとに「警告」「情報」「非表示」を選べます。次のウィンドウ検査とクイック検査に反映され、保存するレポートの件数も変わります。エラーと SDK の実測値・ランクは変わりません。
- **容量の警告値** は項目ごとに 0.1 MB 単位で変更できます。0 にするとその項目の警告をオフにできます。SDK の上限を超えた場合のエラーは常に有効です。以前の設定が保存されている場合はその値を引き継ぎます。**警告の設定を初期値に戻す** を押すと、容量の警告値は SDK 上限の 75% に戻り、ほかの警告設定も初期化されます。
- **照明の警告しきい値** は、標準照明で白飛び 10%、黒つぶれ 20%、強い照明で白飛び 25%、暗い場所で黒つぶれ 25% が初期値です。検出面積がこの割合を超えると警告します。暗所での光りすぎは別に判定し、平均輝度が 0.25 を超え、かつ標準照明の 55% を超えた場合に警告します。**警告の設定を初期値に戻す** でリセットできます。

## よくある質問

### アバターを指定しても検査できません

**VRC Avatar Descriptor なし** と表示される場合は、衣装や髪だけを指定していないか確認します。Hierarchy で **VRC Avatar Descriptor** が付いているオブジェクトを選び直します。Play モード中なら停止してから試してください。

### PC と Quest の両方を確認するには？

同期設定やボーンの差は、[PC と Quest の比較](#pc-と-quest-の比較)で確認できます。それぞれのパフォーマンスを調べるときは、PC 用のアバターを指定し、**検査対象** を **PC** にして検査します。必要なら結果を保存し、次に Quest 用のアバターを指定して **Quest** で検査します。対象を切り替えたら、表示されている結果の環境と検査時刻も確認してください。

### ビルド容量が未計測のままです

通常の検査だけではビルド容量は確定しません。シーン上のアバターを選んで **概要 → ビルドして計測** を実行します。Unity を再起動したときや対象を変えたときも、[計測手順](#ダウンロードと展開後の容量)を確認してください。

## コマンドラインで検査する

複数のアバターをまとめて検査するときに使えます。対象の Unity プロジェクトを閉じてから、Unity の実行ファイル、プロジェクト、検査対象のパスを環境に合わせて指定します。

Windows のコマンドプロンプトで実行する例です。

```bat
"%ProgramFiles%\Unity\Hub\Editor\2022.3.22f1\Editor\Unity.exe" -batchmode -projectPath "D:\Projects\AvatarTest" -executeMethod VrcAvatarChecker.AvatarCheckerBatch.Run -avatarPath "Assets/Avatar.prefab;Assets/Test.unity" -checkerOut "D:\Reports\AvatarTest"
```

| 引数 | 動作 |
| --- | --- |
| **-avatarPath** | プレハブやシーンのパスを **Assets/** から指定します。複数指定するときはセミコロンで区切ります。省略すると **Assets/** 内の対象を検索します。 |
| **-checkerOut** | 出力先のフォルダーを指定します。省略時はプロジェクト直下の **natuAvatarCheckerReports/** です。 |
| **-noNdmf** | NDMF の適用を省きます。 |
| **-noCapture** | 照明とセーフティの撮影を省きます。画像が必要な場合は **-nographics** も付けずに実行してください。 |

出力先には **summary.txt** と、アバターごとのレポートが作成されます。

| 終了コード | 意味 |
| --- | --- |
| **0** | 検査エラーなし。警告のみの場合を含みます。 |
| **1** | 検査エラーあり |
| **2** | ツールの実行中に例外が発生 |
| **3** | 検査対象が見つからなかった |
