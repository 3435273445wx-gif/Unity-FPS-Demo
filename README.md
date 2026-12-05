# Unity-FPS-Demo

基于 **Unity 2022.3.62f3c1**（Built-in Render Pipeline）开发的第一人称射击（FPS）练习 Demo，聚焦角色物理移动、武器射击手感、开镜对齐、对象池性能优化与动态 HUD 实现。

<!-- SCREENSHOTS_START -->
## 实机画面预览

### 腰射与动态准星 HUD
![腰射与动态准星](docs/preview_hipfire.jpg)

### 开镜瞄准（ADS）
![开镜瞄准](docs/preview_ads.jpg)
<!-- SCREENSHOTS_END -->

## 核心功能与优化亮点

- **角色控制与物理手感（`Assets/脚本/PlayerControl.cs`）**
  - 刚体移动与跳跃在 `FixedUpdate` 中驱动，冻结刚体旋转并开启插值；内置离地缓冲（Coyote Time）与跳跃预输入。
  - 使用 `Physics.OverlapSphereNonAlloc` 做零 GC 接地检测，并自动排除玩家自身碰撞体。
  - 开镜时自动平滑过渡 FOV 并按比例降低鼠标灵敏度，支持视角后坐力上跳/回正、武器随动及脚步/跳跃音效。
  - 自动将武器对齐到官方动画插槽 `P_LPSP_Inventory`，并提供 Inspector 实时微调腰射/开镜偏移参数。
- **武器射击与性能优化（`Assets/脚本/Weapon.cs`、`Assets/脚本/Builet.cs`）**
  - 使用 `Physics.RaycastNonAlloc` 计算准星汇聚点，自动跳过玩家自身碰撞体并防止贴墙反向偏折。
  - 内置子弹对象池，消除连发时的频繁 `Instantiate`/`Destroy` GC 卡顿；仅在对象池创建时忽略一次玩家碰撞。
  - 支持弹匣容量、备弹管理、`R` 键换弹与空仓自动换弹，并联动角色 Animator 的开火/换弹动作层。
  - 采用 `ContinuousDynamic` 防穿墙，修复子弹命中后 `TrailRenderer` 拖尾瞬间消失问题，命中点播放 3D 音效与粒子特效。
- **动态准星与弹药 HUD（`Assets/脚本/FpsHudController.cs`）**
  - 十字准星随移动、奔跑、腾空与开火动态扩散，开镜时平滑收拢并淡出。
  - 右下角显示当前弹药/备弹（低弹药变色预警）与换弹进度条。
- **编辑器一键装配工具（`Assets/Editor/FpsSceneOptimizerEditor.cs`）**
  - 在 Unity 顶部菜单提供 `Tools -> FPS 练习优化 -> 一键优化当前场景`，支持一键对齐枪位、生成可编辑 HUD 与调优常用参数（支持 `Ctrl+Z` 撤销）。

## 操作按键

| 按键 | 功能 |
|---|---|
| `W / A / S / D` | 移动 |
| `Left Shift` | 奔跑 |
| `Space` | 跳跃 |
| `鼠标左键` | 连续射击 |
| `按住鼠标右键` | 开镜瞄准（ADS） |
| `R` | 换弹 |
| `Esc` | 释放鼠标（点击画面左键重新锁定） |

## 关于第三方资源说明

为遵守第三方资源授权协议并保持 Git 仓库轻量，本公开仓库**仅包含自研 C# 脚本、编辑器工具、场景与项目配置**，已通过 `.gitignore` 排除体积较大的第三方美术与音效资源包（如 *Low Poly Shooter Pack - Free Sample*、*LowPolyBuildings* 等）。如需完整运行场景画面，请在 Unity Asset Store 自行导入对应免费资源包后打开 `Assets/Scenes/CityNew.unity`。
