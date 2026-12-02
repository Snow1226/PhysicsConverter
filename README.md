## Physics Converter  
VRC用にセットアップしたアバターのPhysboneを別パッケージのImitatedPhysicsに変換し、  
VirtualMotionCaptureで使用するためのエクスポーターです。  
※MagicaCloth2への変換は仕様的に厳しい衣装が目立ってきたため終了しました。

揺れ具合等おかしい場合は、  
使用しているアバターと衣装のBOOTH URL、どの部分がおかしいか等を添えてIssueを立てていただけると検討するかもしれません。  
  
UnityのCloth、VRM SpringBoneは別途設定してあればそのまま出力され動作します。
  
### 必要なもの
- [Imitated Physics](https://github.com/Snow1226/ImitatedPhysics)   
- [ModularAvatar](https://modular-avatar.nadena.dev/ja)  
プロジェクトに事前にインポートしておいてください。

### Install
VRChat Creater CompanionまたはALCOMをインストールし、  
以下のリンクをクリックし、Add to VCCを押してVPMリポジトリを追加した後、  
プロジェクトにPhysicConverterをインポートしてください。  
[VPM Repository](https://snow1226.github.io/vpm-repos/)  

### 使い方
UnityProjectを開き、ツールバーのTool→Neigerium→Physics Converterを選択し、変換ウインドウを開いてください。  
Target Avatarに変換したいVRC用アバターをドラッグ＆ドロップで入れるとボタンが出てきます。  
- Avatar Convert : VRC用アバターをVMC等で使用できる形へ変換を行います。  
-- ModularAvatar BakeAvatar ：　通常オンのままで使用します。オフにするとPhysBoneの変換のみ行います。
-- Add HandCollider ： PhysBoneの手コライダーを再現するために、手の指先にコライダーを追加します。揺れもの側にAllowCollisionが設定されている必要があります。
-- Add GrabController : 手に揺れものを掴むためのGrabControllerを追加します。揺れもの側にAllow Grabが設定されている必要があります。
-- 変換時に削除するオブジェクト : アバター直下でVRC以外では不要なオブジェクトを選択します。（例：LightLimiｔChanger・VirtualLens等）  
事前にEditorOnlyにしてあれば選択する必要はありません。


- Expout : VMCMod向けの出力を行います。上記で変換したアバターをTargetAvatarに入れます。（変換時に自動で入ります）  
  


