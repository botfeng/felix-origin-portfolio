# 作品集技术总结

[English case study](PORTFOLIO.md) · [项目主页](../README_CN.md)

游戏实机演示 · [Bilibili](https://www.bilibili.com/video/BV1MUkQzSEsa/) · [YouTube](https://youtu.be/nPqSEPD28CI)

**独立开发者兼技术负责人**

我主导《菲利克斯：起源》从概念和初期原型走到完整可玩的春境首章，并交付可供审核的 Windows 候选。我制定需求、选择架构和技术、协调并行工作，并负责实机验收和版本发布决策。项目采用 AI 辅助开发，并使用合法授权的第三方资产。

以下五个案例分别展示我主导的决策及用于验证实现的实际证据。

## 1. 重构三职业普攻连招

- **问题。** 原普攻以单次攻击为主，近战和远程已有各自的伤害与投射物流程。
- **设计决策。** 我规定只保留一个续段输入，明确合法取消窗，并让游戏逻辑控制接触时刻。完整连招的持续伤害目标为原基线 ±10%。
- **实现。** 统一配置登记各段，继续走既有伤害系统。弓箭手第四段的两箭有各自独立的释放与命中结算。 [连招](../Assets/Felix/Runtime/Gameplay/Combat/PrimaryAttackSequence.cs) · [配置](../Assets/Felix/Resources/PrimaryAttackChains.json) · [命中序列](../Assets/Felix/Runtime/Core/Combat/CombatHitSequence.cs)
- **验证。** 固定 60 Hz，使用同一 1.85 米目标，每职业 20 次有效起手。Windows 记录核对六套角色的完整段序。
- **结果。** 交付三个职业的 13 个普攻连招阶段和 26 段动作。持续伤害相对旧基线为剑士 −3.5%、魔法师 +1.2%、弓箭手 +1.3%。 [实测口径](COMBAT.md)

## 2. 协调角色移动与动画状态

- **问题。** 角色控制器和表现层的职责曾交叉。更新攻击姿态可能影响移动、骑乘或蓄力瞄准。
- **设计决策。** 我明确移动控制器负责实际位移，角色适配器负责播放动作，保留已验收移动及骑乘表现。
- **实现。** 六套角色绑定各自的动画控制器，编辑器检查动作 ID、时长与接触标记，原移动代码负责碰撞。 [移动控制器](../Assets/Felix/Runtime/Characters/ThirdPersonPlayerController.cs) · [角色适配器](../Assets/Felix/Runtime/Gameplay/Presentation/ReviewedActor.cs) · [编辑器检查](../Assets/Felix/Editor/PrimaryAttackIntegration.cs)
- **验证。** 编辑器检查六套绑定和保留的移动层。最终 Windows 候选记录实际 Animator 状态和游戏接触或发射事件。
- **结果。** 动作可独立更新，旧攻击表现可回退，移动物理无需改变，伤害仍由原有游戏逻辑结算。 [动画接入](ANIMATION.md)

## 3. 分离自动索敌与主动瞄准

- **问题。** 远程普攻需要自动选敌，精确射击又需要主动输入。取消、发射和开菜单后还需恢复镜头与准星。
- **设计决策。** 我定义普攻自动索敌和无常驻准星的探索状态，并保留右肩主动蓄力与手动弱点瞄准。
- **实现。** 每次发射重新检查距离、朝向与遮挡，优先维持有效目标，无目标时沿人物方向发射。瞄准由运行时状态负责。 [RangedCombat](../Assets/Felix/Runtime/Gameplay/Combat/RangedCombat.cs) · [输入适配器](../Assets/Felix/Runtime/Input/PlayerInputAdapter.cs)
- **验证。** 早期 Windows 集成检查对四套远程角色分别覆盖 17 项瞄准及准星行为。后续最终候选记录弓箭手实际击败洞穴双敌。
- **结果。** 普通射击与精确瞄准具备独立输入和镜头行为，仍复用已有投射物流程。 [验证记录](VERIFICATION.md)

## 4. 持久化跨场景任务与角色进度

- **问题。** 地图替换可能使旧坐标失效，打断任务或导致读档后重复获得奖励。
- **设计决策。** 我用稳定 ID 和真实场景挂点协调地图与任务，要求存档具备版本迁移及确认恢复流程。
- **实现。** 运行时增量加载区域、解析存档地点并更新持久化任务事件。JSON 快照通过临时文件、原子替换和备份恢复保存。 [世界协调](../Assets/Felix/Runtime/Gameplay/Adventure/AdventureWorld.cs) · [进度状态](../Assets/Felix/Runtime/Core/Adventure/CampaignProgress.cs) · [存档实现](../Assets/Felix/Runtime/Gameplay/Adventure/AdventureSaveStore.cs)
- **验证。** 候选样例覆盖 v6、v7、v8 旧档、有效落点、持久任务进度与一次性奖励恢复。首章配置包含 40 个阶段及 13 组遭遇。
- **结果。** 春境首章串起住宅、传送、探索和战斗，角色与任务进度可以随场景切换保存。 [世界与内容](WORLD_SYSTEM.md) · [存档系统](SAVE_SYSTEM.md)

## 5. 用可核验的交付契约协调多 Agent

- **问题。** 并行执行代码、美术和测试时，容易出现共享文件冲突、动作版本不一致或接入时序偏差。
- **设计决策。** 我划定 Unity、二维和三维工作边界，约定文件归属、稳定接口、许可审查与统一接入入口。
- **实现。** 交付记录包含稳定 ID、GUID、哈希、验证条件及回退点。我审批候选改动与资源选型，并负责 Git 管理和发布确认。 [协作流程](DEVELOPMENT_WORKFLOW.md) · [编辑器检查](../Assets/Felix/Editor/PrimaryAttackIntegration.cs)
- **验证。** 源码检查、自动化测试和独立 Windows 采样为实机验收提供证据。公开快照可脱离 Unity 运行 26 项现有核心测试。原 Windows 洞穴战斗在 RTX 4060 Laptop、1920×1080 中画质下采样 11.53 秒，平均 59.85 FPS，P95 16.68 ms。
- **结果。** 形成可独立复现的核心测试、可追查的候选交付和独立的公开作品集，受许可限制的生产资产继续单独保存。 [核心验证](BUILD_GUIDE.md) · [性能条件](RENDERING.md)
