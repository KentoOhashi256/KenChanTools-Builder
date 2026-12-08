# KenChanTools Builder

Unity の中の1つの画面から、Android・Windows・Web・iOS と Build Profile を、開発用（Development）・配布用（Release）を選んでまとめてビルドする。

## 入れ方

Unity 6000.3 以上。PC に Git のコマンドが要る（GitHub Desktop だけの人は、Git を別に入れる）。

使うプロジェクトの `Packages/manifest.json` の `dependencies` に1行足す（Package Manager の「Install package from git URL」に URL を貼っても同じ）。

```json
"com.kenchantools.builder": "https://github.com/KentoOhashi256/KenChanTools-Builder.git#v0.1.0"
```

更新は、末尾の版（`#v0.1.0`）を変える。

## 使い方

1. メニュー「KenChanTools > Builder」を開く。
2. 「ビルド」タブで、ビルドするデバイスの列にチェックを入れ、ビルドの種類と出力先を選ぶ。
3. 「ビルド開始」を押す。今開いているデバイスから1つずつ続けてビルドし、最後に元のデバイスへ戻る。

先に用意しておく物は、Unity の Build Profiles の画面のシーン一覧だけ（Unity でふつうにビルドするときと同じ）。前回の値は覚えているので、2回目からは開いて「ビルド開始」を押すだけで済む。

- 出力先の既定は、プロジェクトの隣の `Builds` フォルダ。
- ビルドの間は Unity を操作できない。1本終わるごとに画面が更新される。
- 待っている列は「このビルドを中止」で外せる。動いている1本は、Unity の進み具合の画面の Cancel で止める。

できるファイルの名前は `<製品名>_Ver<バージョン>_<デバイス>_<dev|rel>_<コミット7桁>` になる。

- コミットしていない変更があれば、末尾に `-dirty` が付く。
- Git で管理していないプロジェクトでは、コミットの所が `nogit` になる。
- 同じ名前があれば番号を付け、上書きしない。

製品名を変えると、`ProjectSettings/KenChanToolsBuilder.json` に保存される（チームで共有するなら、コミットする）。前回の選択は、その人の PC にだけ残る。

## 止めること

- 選んだ種類（Development・Release）と違う種類でビルドされたら、失敗にする。
- シーン一覧に載っているのにファイルが無いシーンがあれば、ビルドの前に止める。

## この版でできないこと

この版（0.1.0）でビルドできるのは「この PC」だけ。次の物は、まだ入っていない。

- ほかの PC をビルドサーバーにして頼む仕組み
- push をきっかけにする自動ビルド（「自動ビルド」タブは案内だけ）
- Google Drive・共有フォルダへの送信

## ライセンス

MIT（`LICENSE.md`）
