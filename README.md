# Unity-FPS-Demo

![Unity](https://img.shields.io/badge/Unity-2022.3.62f3c1-000000?logo=unity&logoColor=white)
![Language](https://img.shields.io/badge/C%23-Unity%20Client-239120?logo=csharp&logoColor=white)
![Pipeline](https://img.shields.io/badge/Render%20Pipeline-Built--in-blue)
![Platform](https://img.shields.io/badge/Platform-Windows-0078D6?logo=windows&logoColor=white)

一个面向 **Unity 客户端开发实践** 的第一人称射击（FPS）原型项目。项目重点打磨了 **3D 刚体角色移动与视角手感、开镜机瞄对齐、零 GC 弹道与对象池优化、事件解耦 HUD 以及 Unity Editor 自动化装配工具**。

<!-- SCREENSHOTS_START -->
## 实机画面预览

### 腰射与动态准星 HUD
![腰射与动态准星](docs/preview_hipfire.jpg)

### 开镜瞄准（ADS）
![开镜瞄准](docs/preview_ads.jpg)
<!-- SCREENSHOTS_END -->

---

## 系统架构与模块解耦

项目采用 **职责分离 + 事件解耦** 的模块划分，HUD 与核心战斗逻辑之间不产生强耦合，便于后续扩展武器与敌人模块：

```mermaid
flowchart LR
    Input["玩家输入<br/>(WASD / Mouse / Space / R)"] --> PC["PlayerControl<br/>刚体移动 / 视角解耦 / 开镜 / 后坐力"]
    Input --> W["Weapon<br/>弹匣换弹 / 射线瞄准 / 散布 / 音效"]
    W -->|"ApplyRecoil"| PC
    W -->|"Launch / Recycle"| Pool["Bullet Object Pool<br/>预热子弹对象池"]
    Pool --> B["Builet<br/>ContinuousDynamic / 拖尾淡出 / 3D 命中音效"]
    W -.->|"OnFired / OnAmmoChanged<br/>OnReloadStateChanged"| HUD["FpsHudController<br/>动态准星 / 弹药预警 / 换弹进度条"]
    PC -.->|"AimValue / MoveAmount / IsGrounded"| HUD
    Ed["FpsSceneOptimizerEditor<br/>(Assets/Editor)"] -.->|"一键对齐枪位 / 补齐 AudioListener / 生成 HUD"| PC
```

---

## 关键技术实现与性能优化（工程踩坑复盘）

### 1. 刚体插值与第一人称视角拉扯卡顿修复
- **问题现象**：为平滑移动开启 `RigidbodyInterpolation.Interpolate` 后，在 `Update()` 中直接调用根节点的 `transform.Rotate()`，导致 50Hz 物理插值不断把根物体旋转“拉回”，产生明显的视角拽动感。
- **工程解法**：彻底解耦位移与旋转——带 `Rigidbody` 的胶囊体根节点冻结旋转（仅负责平滑位置插值），水平旋转 `yRotation` 与俯仰角 `xRotation` 统一由不带刚体的子节点 `Head` 在渲染帧按 `Quaternion.Euler(0, yRotation, 0) * Quaternion.Euler(pitch, 0, 0)` 逐帧写入，并使用 `Input.GetAxisRaw` 消除额外平滑延迟，实现高刷屏幕下 1:1 跟手体验。

### 2. 高频连发零 GC（Zero-Allocation）与物理稳定性优化
- **无 GC 射线与接地检测**：采用预分配缓冲的 `Physics.RaycastNonAlloc` 和 `Physics.OverlapSphereNonAlloc`，自动跳过玩家自身子节点碰撞体，避免准星误射自身或受 Layer 配置变化影响；同时设置 `minAimConvergenceDistance` 防止贴墙射击子弹反向偏折。
- **子弹对象池与碰撞缓存**：预热子弹 `Queue<Builet>` 对象池消除连发 `Instantiate/Destroy` GC 尖峰；玩家自身 `Collider[]` 在 `Start()` 一次性缓存，仅在对象池创建实例时忽略一次碰撞；碰撞点读取改用无数组分配的 `collision.GetContact(0)`，刚体启用 `CollisionDetectionMode.ContinuousDynamic` 防止高速弹道穿墙。

### 3. 机瞄对齐修复与 `TrailRenderer` 拖尾生命周期管理
- **机瞄偏轴修复**：排查发现枪械原先挂载在右手 IK 效应器 `Effector Hand Right` 下导致开镜动画偏轴；改为对齐到骨骼官方武器插槽 `P_LPSP_Inventory` 并归零本地变换，同时提供 Inspector 实时可调的 `aimPositionOffset` / `aimRotationOffset` 微调参数。
- **拖尾瞬间消失修复**：原 `TrailRenderer` 位于子弹根物体上，命中后直接 `Destroy(gameObject)` 会导致弹道拖尾瞬间截断。优化为命中后立即停用碰撞体与弹头渲染并设 `trail.emitting = false`，等待 `trail.time` 自然淡出后再 `trail.Clear()` 归还对象池。

### 4. 事件驱动 HUD 与 Unity Editor 自动化工具链
- **事件驱动 UI**：`FpsHudController` 通过订阅 `OnFired`、`OnAmmoChanged`、`OnReloadStateChanged` 事件刷新弹药与换弹提示，避免每帧字符串拼接产生 GC；十字准星根据移动、奔跑、腾空与开火动态扩散，开镜时自动平滑淡出不遮挡机瞄。
- **Editor 自动化工作流**：在 `Assets/Editor/FpsSceneOptimizerEditor.cs` 实现基于 `MenuItem` 与 `Undo` 系统的编辑器扩展，支持在 Unity 顶部菜单一键完成枪位对齐、`AudioListener` 自动补齐、参数调优、可编辑 HUD 生成以及 `F11`/`F12` 实机截图同步。

---

## 核心代码目录结构

```text
Assets/
├── 脚本/
│   ├── PlayerControl.cs            # 角色刚体移动、离地缓冲跳跃、视角解耦、后坐力与脚步音效
│   ├── Weapon.cs                   # 射击控制、弹匣换弹、子弹对象池、无 GC 射线与动画联动
│   ├── Builet.cs                   # 对象池弹道生命周期、防穿墙、拖尾自然淡出与 3D 命中反馈
│   └── FpsHudController.cs         # 事件驱动动态准星、弹药预警与换弹进度条
├── Editor/
│   └── FpsSceneOptimizerEditor.cs  # Unity 编辑器一键场景装配与实机截图工具
└── Scenes/
    └── CityNew.unity               # 第一人称城市靶场测试场景
```

---

## 操作按键

| 按键 | 功能 |
|---|---|
| `W / A / S / D` | 移动 |
| `Left Shift` | 奔跑 |
| `Space` | 跳跃（支持离地缓冲与按键预输入） |
| `鼠标左键` | 连续射击 |
| `按住鼠标右键` | 开镜瞄准（ADS，自动平滑降低灵敏度与切换 FOV） |
| `R` | 换弹（空仓自动换弹） |
| `Esc` | 释放鼠标（点击画面左键重新锁定，防止误开火） |

---

## 后续迭代计划（Roadmap）

- [ ] 接入可移动/巡逻机器人靶标（血量系统、受击反馈 Hitmarker、击毁特效与连杀播报）
- [ ] 扩展数据驱动的多武器切换系统（主/副武器槽位与独立动画配置）
- [ ] 打包 Windows 可执行试玩版并发布至 GitHub Releases

---

## 关于第三方资源说明

为遵守 Unity Asset Store 授权协议并保持代码仓库轻量，本公开仓库**仅包含自研 C# 脚本、编辑器工具、场景与工程配置**，已通过 `.gitignore` 排除大体积第三方美术与音效资源包（如 *Low Poly Shooter Pack - Free Sample*、*LowPolyBuildings* 等）。如需完整渲染场景，可在 Unity Asset Store 导入对应免费资源包后打开 `Assets/Scenes/CityNew.unity`，并点击顶部菜单 `Tools -> FPS 练习优化 -> 一键优化当前场景` 完成自动装配。
