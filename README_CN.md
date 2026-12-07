# FELIX: Origin · 菲利克斯：起源

[English](README.md) · **简体中文**

《菲利克斯：起源》是由一名独立开发者使用 Unity 制作的 AI 辅助第三人称 3D 动作 RPG。这个可玩的 Windows 离线原型讲述学院学员前往春境实践的冒险，包含剧情调查、开放探索和即时战斗。

**[在 Bilibili 看实机](https://www.bilibili.com/video/BV1MUkQzSEsa/)** · [作品集技术总结](docs/PORTFOLIO_CN.md) · [系统架构](docs/ARCHITECTURE.md) · [构建指南](docs/BUILD_GUIDE.md)

## 项目主导与工程贡献

**独立开发者兼技术负责人。** 我主导项目从概念和最初原型推进到可玩的首章及经过验证的 Windows 候选。我制定需求、做架构决策、协调多 Agent 并行工作，并负责实机验收和发布决策。游戏使用合法授权的第三方资产。

- **设计战斗重构。** 我为三职业定义输入缓冲、取消窗口及动画时序契约。同靶控制条件下，重构后的持续普攻伤害与原基线的差异均在 3.5% 以内。 [战斗设计与结果](docs/COMBAT.md)
- **整合地图、任务与存档。** 我用稳定 ID 和接口契约协调场景、任务与美术资产工作。春境首章有 40 个已配置阶段、13 组遭遇，支持世界状态保存和旧档读取。 [世界系统](docs/WORLD_SYSTEM.md) · [存档系统](docs/SAVE_SYSTEM.md)
- **主导验证与交付。** 我制定性能优化约束，审核 Windows 帧时间样本和实机验收结果，并管理 Git 和候选版交付。公开源码提供可独立运行的核心测试。 [验证记录](docs/VERIFICATION.md) · [技术案例](docs/PORTFOLIO_CN.md)

## 游戏实机演示

[![在 Bilibili 观看《FELIX: Origin》实机演示。画面中魔法师正面对战烽台守卫。](media/screenshots/05-boss.jpg)](https://www.bilibili.com/video/BV1MUkQzSEsa/)

**[在 Bilibili 观看](https://www.bilibili.com/video/BV1MUkQzSEsa/)** · [在 YouTube 观看](https://youtu.be/nPqSEPD28CI)

## 可玩内容

- **创建角色。** 剑士、魔法师和弓箭手是三个可玩职业。每个职业均有男女两套角色适配，共六套外观。第三人称移动、摄像机和实时 3D 预览与游戏中的角色共用配置。
- **战斗与瞄准。** 剑士和魔法师各四段地面普攻，弓箭手五段，第四段独立发射两箭。战斗包含输入缓冲、可取消的恢复窗口、自动索敌、右肩主动蓄力瞄准、近战与投射物碰撞、弱点、敌人寻路与 Boss 遭遇。
- **推进春境首章。** 学院为独立场景，春境与雪境共享连续地形。春境有四项首章任务、学院往返住宅的传送门、支线与探索、洞穴地图、NPC 和实际遭遇。雪境山口可在首章结束后开放，当前候选没有第二章可玩内容。
- **角色成长与恢复。** 数据驱动的职业及技能体系连接装备、背包、商店、工坊和住宅仓库。本地版本化存档保存角色、任务与世界状态，支持旧档迁移与异常恢复。

本页对应具备完整可玩春境首章及新版普攻连招的 Windows 原型。后续独立画质实验另行验证。 [验证范围](docs/VERIFICATION.md)

## 实机画面

| 角色创建 | 弓箭手正对洞穴敌人 |
| :---: | :---: |
| ![角色创建的实时人物预览](media/screenshots/01-creation.jpg) | ![实战中弓箭手正面对准敌人](media/screenshots/04-combat.jpg) |
| **春境村庄** | **春境地表地图** |
| ![可进入的春境村庄和周边道路](media/screenshots/03-spring.jpg) | ![有锚点和任务标记的春境地表地图](media/screenshots/07-map.jpg) |
| **角色与成长** | **冒险背包** |
| ![实时人物和成长页面](media/screenshots/06-growth.jpg) | ![背包及装备入口](media/screenshots/08-inventory.jpg) |

截图均取自英文界面的 Windows 独立候选。 [查看全部七张实机画面和出处](media/screenshots/README.md)

## 工程实现

| 领域 | 实现 |
| --- | --- |
| 模块边界 | 无 Unity 引擎引用的 C# 核心承载规则，数据层和运行时适配各自负责配置与表现。编辑器工具负责资产接入、验证与打包。 [架构](docs/ARCHITECTURE.md) |
| 战斗时序 | 游戏时钟控制接触窗口，单槽输入缓冲驱动接续，动画与现有伤害系统读取实际状态。 [战斗](docs/COMBAT.md) · [动画](docs/ANIMATION.md) |
| 世界与存档 | 场景增量加载、命名玩法挂点和持久化任务事件，以版本化 JSON、原子替换和备份恢复为支撑。 [世界](docs/WORLD_SYSTEM.md) · [存档](docs/SAVE_SYSTEM.md) |
| 接入与性能 | 核查 GUID 和资产哈希。Unity 专项测试、Windows Player 轨迹、性能采样与负责人实机体验分别提供不同证据。 [渲染](docs/RENDERING.md) · [开发流程](docs/DEVELOPMENT_WORKFLOW.md) |

**技术栈。** Unity 6.3 LTS（6000.3.29f1）、C#、URP 17.3.0、Input System、AI Navigation 与 NavMesh、Humanoid Animator 与部分 PlayableGraph、Unity Test Framework、项目 HLSL 着色器与 Unity Shader Graph 资产、JSON、Git/Git LFS 与 Blender。Windows 游戏运行时离线。

### 核心源码导航

| 领域 | 推荐阅读 |
| --- | --- |
| C# 核心逻辑 | [核心代码](Assets/Felix/Runtime/Core/) · [战斗单位与伤害状态](Assets/Felix/Runtime/Core/Combat/Combatant.cs) |
| 战斗状态与命中时序 | [CombatAttack](Assets/Felix/Runtime/Core/Combat/CombatAttack.cs) · [命中去重](Assets/Felix/Runtime/Core/Combat/CombatHitSequence.cs) |
| 普攻连招与输入缓冲 | [PrimaryAttackSequence](Assets/Felix/Runtime/Gameplay/Combat/PrimaryAttackSequence.cs) · [运行时输入路由](Assets/Felix/Runtime/Gameplay/Combat/CombatPracticeArena.cs) |
| 数据驱动配置 | [普攻配置](Assets/Felix/Resources/PrimaryAttackChains.json) · [配置读取](Assets/Felix/Runtime/Data/PrimaryAttackCatalog.cs) · [章节阶段](Assets/Felix/Resources/M11Chapter.json) |
| 存档与版本迁移 | [存档写入、恢复及版本校验](Assets/Felix/Runtime/Gameplay/Adventure/AdventureSaveStore.cs) · [核心存档结构及旧字段处理](Assets/Felix/Runtime/Core/Adventure/TrialCharacter.cs) |
| 自动化测试 | [已有 NUnit 测试](Assets/Felix/Tests/EditMode/) · [独立测试工程](dotnet/Felix.Core.Tests/Felix.Core.Tests.csproj) |
| Unity 编辑器工具 | [动画绑定与时序验证](Assets/Felix/Editor/PrimaryAttackIntegration.cs) |

## 已核对结果

| 证据 | 记录结果 |
| --- | --- |
| 战斗内容 | 六套外观、13 个普攻连招阶段及 26 段正式接入的动作。六套角色均在 Windows 技术检查中进入预期 Animator 状态。 [动画](docs/ANIMATION.md) |
| 春境首章 | 四项任务、40 个已配置阶段、13 组遭遇。 [章节记录](docs/VERIFICATION.md) |
| 持续普攻输出 | 同靶固定 60 Hz 对照。剑士 −3.5%、魔法师 +1.2%、弓箭手 +1.3%。 [口径与具体 DPS](docs/COMBAT.md) |
| Windows 性能 | 洞穴战斗 11.53 秒样本平均 59.85 FPS、P95 16.68 ms。RTX 4060 Laptop、i7-14650HX、D3D11、1920×1080、中画质、Render Scale 1.0、60 FPS 上限。 [范围及其他样本](docs/RENDERING.md) |

## 开发流程

划定任务边界、共用可核对的接入契约，并单独验收候选，便于追踪玩法、工具与美术交付各自的变更。 [开发流程](docs/DEVELOPMENT_WORKFLOW.md) · [第三方授权](THIRD_PARTY_NOTICES.md)

## 源码与运行

用 .NET SDK 可独立构建 C# 核心并运行 26 项已有测试。完整 Unity 工程需要授权资产和内部交付文件，这份源码快照无法构建完整 Windows 程序。 [构建与测试指南](docs/BUILD_GUIDE.md) · [技术文档索引](docs/README.md)
