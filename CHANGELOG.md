## v.1.2.0
- VRC Contact Sender/Receiver代替のImitated Contactを変換内容に追加。
- VRC Avatar Descriptor代替のImitated Descriptorを変換内容に追加。
- Expressionメニュー代替の追加

## v.1.1.4
- パーティクルシェーダー差し替えをExport時のみに変更

## v.1.1.3
- パーティクルシェーダーを変換した際に、マテリアルを生成するように変更

## v.1.1.2
- BeatSaberにSpoutで送信する際に、パーティクルがアルファ値を書き込まないため見えなくなる問題に対応するため、代替シェーダーに差し替える機能の追加

## v.1.1.1
- VMCModのインストールにバージョンチェックを追加。
- Warudo Runtimeインストール時に管理権限が必要な場合の処理を追加。

## v.1.1.0
- VMC Mod/Warudo Runtimeのインストール機能の追加

## v.1.0.0
- MagicaCloth2から独自Physicsに変更。

## v.0.4.0
- MA ShapeChangerのDeleteを再現。
- 実験用に入れていたMagicaClothのBoneCloth、AutomaticMeshが入っていたので削除。（揺れ具合が変わるため）
  
## v.0.3.4
- IgnoreBoneの移動タイミングを変更。
- 変換後に暴れるボーンを修正するボタンの追加。

## v.0.3.3
- 揺れ調整。

## v.0.3.2
- PhysboneのIgnoreTransformにも空欄があるとエラーになる問題を修正。

## v.0.3.1
- Physboneのコライダーに空欄があるとエラーになる問題を修正。
- 
## v.0.3.0  
- 機能追加に伴いUIを変更。  
- PhysboneをMagicaCloth2に変換のみ行うオプションを追加。  
- PhysboneのIgnoreTransformを再現するオプションを追加。  
- 非アクティブなPhysboneを変換せず削除するオプションを追加。  
- PhysboneがDisableの場合MagicaClothもDisableにするように修正。  
- 揺れ具合の調整。  

## v.0.2.1
- VRC AvatarDescripterが対象を返さない場合に手コライダーが生成されない問題を修正。
  
## v.0.2.0  
- PhysboneのAllow Collisionを一旦手と指のみ対応。
- RootBoneを再調整
- InsideColliderをPlaneColliderで囲むことで暫定対応
- PhysboneとInsideColliderを使用したConstraintは再現ができないためAimConstraintに置き換え
- VRC Constraintの変換でAxis Lockが漏れていたので対応。
- Gravityが強めの場合の変換を調整。
  
## v.0.1.4
- 変換前の不要オブジェクト削除を、名前で指定から一覧からチェックして削除に変更。
## v.0.1.3
- 出力前にAnimationControllerを空にするように変更。
## v.0.1.2
- コライダーのスケールがBakeAvatarで変更される可能性があるため、BakeAvatar後にコライダーのスケールを元に戻すように変更。
## v.0.1.1
- Initial release.