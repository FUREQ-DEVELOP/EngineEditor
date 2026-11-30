# EngineEditor

GameEngineを使用するゲーム制作エディターです。

## 開発目標

- シーン編集
- ゲームオブジェクト編集
- インスペクター
- アセットブラウザー
- レベル編集
- ゲームプレビュー
- エディター拡張機構

## 技術方針

Windows / WPF / C# / ネイティブエンジン連携

## 依存関係

GameEngine SDKを使用します。

統合開発時はEngineWorkspaceで管理するGameEngineを参照し、依存関係の重複を避けます。

## 管理担当

Engine-Team

## 開発状況

最小版の Aeris Editor を実装中です。Hierarchy / Scene / Inspector / Project / Package Manager を備え、GameEngine のシーンに Cube を追加し、Transform 編集と JSON 保存・再読込ができます。シーンプレビューは初回起動から ATMERA の基本 SDK を使用し、D3D11 / D3D12 を切り替えられます。ビルド時に RenderingLibrary の検証済み基本 SDK を取り込み、Bloom などの追加機能だけをプロジェクト単位で取得します。Visual Studio 2022 と .NET 9 で `src/Aeris.Editor/Aeris.Editor.csproj` を開けます。統合ソリューションは EngineWorkspace 側です。

## ライセンス

未決定。

## 利用方法

- 作業は `main` からブランチを作成し、Pull Requestで提案してください。
- タスクはGitHub Issues / Projectsで管理します。
- 変更の責務: EngineEditor。担当Team: `Engine-Team`。
- 依存関係や開発状況は [DevelopmentDocs](https://github.com/FUREQ-DEVELOP/DevelopmentDocs) を参照してください。
