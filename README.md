# Mag Load Progression

适用于 SPT 4.1.6（EFT 0.16.9.5 离线版）的独立**纯服务端**模组：调整“弹匣训练（Mag Drills）”精英技能下，往弹匣里逐发装弹时冷却缩减的速度。

当前版本 `0.1.0`，支持 `SPT ~4.1.0`。它是一个服务端 DLL，不需要、也不包含 BepInEx 客户端插件。

> **发布方式：仅提供源码。** 本仓库不提供 GitHub Release、预编译 DLL、压缩包或自动安装脚本；请按下文“构建”和“安装”自行生成并手动部署。`bin\Release\` 只是本地构建输出目录，不是发布页上的 Release 资产。

**SVM 兼容性（2026-12-17 复核）**：本机当前 SVM 2.2.3.0 使用 `Normal` 预设时不会修改或覆盖 `LoadTimeSpeedProgress`，因此不影响本模组的调节值；详见下文“共存与覆盖审查”。这是只读静态核查，未启动服务端或进行游戏内实测。

## 功能范围

- 修改 SPT 内存中的 `GlobalTable.Configuration.LoadTimeSpeedProgress`，从而改变客户端每装一发后冷却的递减幅度。
- **全局生效**：所有弹匣、所有角色。它不是按武器、弹匣或角色分别配置的。
- **仅弹匣训练精英（满级）的逐发加速阶段生效**：客户端只在 `MagDrillsLoadProgression` 为真时执行递减；非精英角色看不到变化。
- 受客户端硬编码的 **40% 冷却下限**限制。本模组无法突破这个下限，也无法让非精英生效。
- 第一发的基础冷却、卸弹、技能其它数值、弹匣模板和其它 `globals` 字段均不修改；弹匣 Debuff 由其它模组（例如 NoMagDebuff）负责。
- 不直接编辑 `SPT_Data/database/globals.json`。重启服务端后，内存中的值会重新从磁盘 `globals.json` 和其他模组逻辑开始计算。

## 工作原理

记 `p = LoadTimeSpeedProgress`，`S` 为第一发的冷却时间（由 `BaseLoadTime`、`MagDrillsLoadSpeed`、弹匣的 `LoadUnloadModifier` 等算出的 `single`）。精英角色的逐发过程是：

```text
第 1 发冷却 = S
此后每装完一发：
  下一发冷却 = clamp(当前冷却 - S × p / 100, 0.4 × S, 10)
```

因此：

- 每装一发，下一发冷却减少“第一发冷却 `S` 的 `p%`”；不是对当前冷却乘 `(1 - p%)`。
- 冷却最低只能到 `0.4 × S`。需要的递减次数约为 `ceil(60 / p)`；从大约第 `ceil(60 / p) + 1` 发开始，冷却停在 `0.4 × S`。
- `p = 0` 表示关闭逐发加速，冷却保持为 `S`；`p > 60` 在客户端不会带来额外效果。
- 卸弹状态机传入的精英标志固定为 `false`，所以该字段不影响卸弹。
- 客户端在进入战局时从服务端获取 globals。修改配置或安装模组后，需要**重启服务端并重新开局**；当前不支持热重载。

以上是冷却计时公式。实际装填还涉及动画等耗时，下表的“冷却计时约省”只统计这些逐发等待时间，不等于实测的总装填秒数。

## 配置

配置文件是模组目录下的 `config.json`，启动时读取一次：

```json
{
  "enabled": true,
  "loadTimeSpeedProgress": 5,
  "guardEnabled": false,
  "writeReport": true
}
```

| 字段 | 默认值 | 说明 |
| --- | --- | --- |
| `enabled` | `true` | `false` 时不改 `LoadTimeSpeedProgress`，也不写报告；启动日志会记录当前原值。 |
| `loadTimeSpeedProgress` | `5` | 每发递减幅度，有效范围 `[0, 60]`。游戏原版值是 `1`；本模组默认采用用户选定的“中等 5”。 |
| `guardEnabled` | `false` | 可选运行时守护。开启后在服务端更新周期检查字段，发现被改离目标值就重新应用并记录日志。默认关闭。 |
| `writeReport` | `true` | 启用且开始应用时，在模组目录写入 `report.json`，记录 `before` / `after` 等启动结果。 |

### 校验规则

- `loadTimeSpeedProgress` 必须是 JSON 数字，且为有限值、位于 `0` 到 `60`（含端点）。小数也允许。
- 某个字段无效（类型不对、越界、`NaN`/非有限值或无法解析为数字）时，**仅该字段**回退到默认值，并在日志中记录 `config` 警告。未知键警告后忽略。整个 JSON 无法解析时，全部使用默认值。
- `> 60` 虽然客户端本身不会再加速，但本模组把它视为无效配置：回退为 `5` 并警告，而不是静默接受。
- 配置不会自动写回；需要修改时请手动编辑 `config.json` 后重启服务端。

### 档位参考

| `p` | 每发减少 `S` 的比例 | 递减多少次到 40% 下限 | 从第几发开始按 0.4×S 等待 | 30 发弹匣冷却计时约省 |
| --- | --- | --- | --- | --- |
| `0` | 0% | 不触发 | — | 0% |
| `1`（游戏原版） | 1% | 60 次 | 约第 61 发 | 14.5% |
| `2` | 2% | 30 次 | 约第 31 发 | 29.0% |
| `5`（本模组默认） | 5% | 12 次 | 约第 13 发 | 47.0% |
| `10` | 10% | 6 次 | 约第 7 发 | 53.0% |
| `60`（范围上限） | 60% | 1 次 | 第 2 发 | 58.0% |

“30 发弹匣约省”是相对于 `p = 0` 的逐发冷却总和估算；默认 `p = 5` 时，前 12 发后进入下限，后续每发都按 0.4×S 等待。若要更温和的手感可以改成 `2` 或 `1`。

## 构建

需要 .NET 10 SDK。`MagLoadProgression.csproj` 的 `SptDir` 默认指向 `E:\Escape From Takov\SPT_Runtime`；在其它位置可显式覆盖：

```powershell
dotnet build MagLoadProgression.csproj -c Release -p:SptDir="E:/Escape From Takov/SPT_Runtime"
```

输出位于 `bin\Release\`，包含 `MagLoadProgression.dll`、`package.json`、`config.json`、README 与 LICENSE。项目只引用 SPT 程序集并设置 `Private=false`，不会把服务端 DLL 复制到输出目录。

## 安装

本项目**不提供 Release 成品**，也**不提供自动安装器**：请先按上一节自行构建，再手动复制文件。`bin\Release\` 是本地构建目录，不是 GitHub Release。

1. 关闭 SPT 服务端（不要带着旧进程替换 DLL）。
2. 在仓库根目录执行上面的 `dotnet build ...` 命令，确认 `bin\Release\MagLoadProgression.dll`、`package.json`、`config.json` 已生成。
3. 创建目录（下面是本机默认 `SPT_Runtime` 路径；换用你实际的 SPT 服务端目录）：

   ```text
   E:\Escape From Takov\SPT_Runtime\user\mods\MagLoadProgression\
   ```

4. 将以下**必需文件**从 `bin\Release\` 复制到该目录，并确保它们同级：

   - `MagLoadProgression.dll`
   - `package.json`
   - `config.json`

   `README.md`、`README.en.md`、`LICENSE` 和 `MagLoadProgression.pdb` 可选，不影响运行。不要把 `SPT_Runtime` 根目录的 SPT DLL 一起复制；也不需要在 `BepInEx\plugins` 安装任何文件。
5. 如需调档，先编辑模组目录里的 `config.json`（建议第一次保持默认 `loadTimeSpeedProgress: 5`）。模组启动时只读一次配置，不存在热重载。
6. 启动 SPT 服务端，确认日志出现 `[MagLoadProgression]` 的 `original=... -> new=...` 行；随后**重新进入战局**让客户端重新获取 globals。

安装后的目录应至少类似：

```text
MagLoadProgression\
├─ MagLoadProgression.dll
├─ package.json
└─ config.json
```

更新版本时，先停服务端，用新构建的 `MagLoadProgression.dll`（以及新版要求时的其它文件）替换，保留自己的 `config.json`，再启动并重新开局。本次交付没有自动安装、启动服务端或执行 Git 提交/推送。

## 日志与报告

启用并成功读写时，启动日志会同时给出原值、新值、档位说明和守护状态，例如 `p` 从默认的 `1` 调到 `5`：

```text
[MagLoadProgression] GlobalTable.Configuration.LoadTimeSpeedProgress original=1 -> new=5 (applied); per-round decrement 5% of the first-round single-shot cooldown; 40% client floor after about 12 decrements (from about round 13, then it stops decreasing); elite Mag Drills only; applies to all magazines and characters; guardEnabled=false. Restart the server and start a new raid to load this value.
[MagLoadProgression] Coexistence: mods that only change other globals fields (for example BaseLoadTime or BaseUnloadTime) do not overwrite LoadTimeSpeedProgress; a mod that writes LoadTimeSpeedProgress after this mod can override it (last writer wins). With guardEnabled=true, later drift is re-applied on an update tick; inspect this log, report.json and search other mods for LoadTimeSpeedProgress.
```

若原值已经是 `5`，状态为 `unchanged`；若其它模组已把字段改离目标值，启动时会记录 `before` / `after` 并应用为配置值；若赋值后立即回读不一致，会记录 `mismatch` 警告，提醒可能有其它模组或 setter 钩子覆盖。

`writeReport=true` 时，`report.json` 写在 DLL 同目录，主要字段：

| 字段 | 内容 |
| --- | --- |
| `generatedAt` / `mod` / `field` | 生成时间、模组名、被修改的字段 |
| `config` / `configWarnings` | 生效配置与配置校验警告 |
| `before` / `after` | 应用前值与应用后回读值 |
| `changed` | `before` 与 `after` 是否不同 |
| `status` / `error` | `status` 为 `applied`、`unchanged`、`mismatch` 或 `failed`；`error` 是回读不一致或失败说明，正常时为 `null` |

`report.json` 是运行期产物，已在 `.gitignore` 中忽略。`enabled=false` 时不写报告；守护每次重新应用只写日志，不反复重写报告。旧报告不会被自动删除。

## 可选运行时守护

默认 `guardEnabled=false`：模组只在 `OnLoad` 时写一次字段。如果以后有别的模组在本模组之后写入同一个字段，本模组的值可能被覆盖。

把 `guardEnabled` 设为 `true` 后：

- 每个 `OnUpdate` 周期读取一次当前值；只要与配置目标不等，就重新写入并回读。
- 首次发现漂移立即记录 `guard: ... drift detected` 警告；之后重复漂移的警告最多每 60 秒记录一次，并附带被抑制的条数，避免刷日志。
- 若持续写入失败或回读仍不一致，错误日志也按 60 秒节流。
- 这是**自愈**，不是锁：可以覆盖另一个模组两次更新之间的值，但无法阻止对方再次修改，也不保证最终胜出。只有当确有同字段竞争或你明确需要时再开启。

## 共存与覆盖审查

2026-12-17 再次对本机当前安装做只读复核（基于当前 DLL、预设与磁盘 globals，未启动服务端）：

- **SVM（Server Value Modifier）2.2.3.0，DLL SHA-256 `7A142971404A4D84A20D855837EBED1E1E07921B05BA714C9F49B47BE7CFCADB`：** `Loader\loader.json` 当前选择 `Normal`；`Normal.json` 为 `Items.EnableItems=true`、`AmmoLoadSpeed=1`、`AmmoUnLoadSpeed=1`，整个预设不含 `LoadTimeSpeedProgress`。对当前 DLL 的 96 个类型重新扫描 IL 成员引用：`LoadTimeSpeedProgress` 为 0 处；`SVM.OnLoadAsync` 读取 `Items.EnableItems`，`Sections.Items.ItemsSection()` 在这一段只执行 `BaseUnloadTime *= AmmoUnLoadSpeed` 和 `BaseLoadTime *= AmmoLoadSpeed`。SVM 只改内存，不回写 `globals.json`。
- 重新扫描 `SPT_Runtime\user\mods` 与 `BepInEx\plugins` 下共 **119 个 DLL**（ASCII 和 UTF-16 两种字符串匹配），引用 `LoadTimeSpeedProgress` 的 DLL 为 **0** 个。当前**不存在同字段修改模组**。
- **对本模组的结论：** 当前 SVM 不会覆盖 `LoadTimeSpeedProgress`，也不会抵消本模组设置的 `p`。SVM 的 `EnableItems=true` 只触发上述基础时间与其它 Items 项处理；`Normal` 下两个倍率都是 1，`BaseLoadTime` / `BaseUnloadTime` 不变。
- **如果换成非 1 倍率：** `AmmoLoadSpeed ≠ 1` 会缩放 `BaseLoadTime`，也就是同时缩放 `S`、每发递减量 `S×p/100` 和 40% 下限的绝对值 `0.4×S`。这是**叠加**，不是覆盖：本模组对 `LoadTimeSpeedProgress` 的赋值仍独立生效。磁盘 `globals.json` 当前为 `BaseLoadTime=0.85`、`BaseUnloadTime=0.3`、`LoadTimeSpeedProgress=1`。
- 修改其它 globals 字段的模组与 `LoadTimeSpeedProgress` 是字段级无冲突。NoMagDebuff 修改的是弹匣模板 `LoadUnloadModifier`，也不改这个字段。

### 如果将来发现同字段模组

- 风险是“后写入者覆盖先写入者”。本模组只在自身 `OnLoad` 时检查原值并应用配置，默认不加守护；如果对方随后写入，对方的值可能覆盖本模组。可以把 `guardEnabled` 设为 `true` 让本模组在下一次更新时自愈并打印警告，或调整/移除冲突模组。
- 检查方法：查看服务端启动日志中本模组的 `original` / `new`、是否出现 `mismatch` 或守护 `drift detected` 警告以及 `report.json`；在冲突模组的 DLL 或源码中搜索 `LoadTimeSpeedProgress`，查看其是在 `OnLoad` 的前后写入还是 `OnUpdate` 持续写入。

以上共存结论来自本机当前 DLL、预设与 `globals.json` 的只读静态核查。本次交付没有启动服务端、没有安装到游戏目录，也没有实测带 SVM 的运行时响应；“SVM 启用时不被覆盖”的结论是代码层面的论证（已确认 `Items.EnableItems=true`），不是实测结果。若 SVM 或其它模组以后更新并开始写入 `LoadTimeSpeedProgress`，请按上一节检查，并考虑开启可选守护。

## 限制

- 纯服务端只改“客户端从服务端拿到的 globals 值”。若客户端侧有其它插件在本地强制设置或缓存 `GlobalConfiguration.LoadTimeSpeedProgress`，本模组不会修改它；请用本模组的启动日志和 `report.json` 判断服务端值。
- 无法突破 40% 下限、无法让非精英生效、无法改变卸弹；这些是客户端逻辑。若要突破限制，需要另行设计并明确授权客户端 Harmony 补丁，本版本不包含。
- 不处理弹匣 Debuff，也不修改 `BaseLoadTime`、`BaseUnloadTime`、`MagDrillsLoadSpeed`、`MagDrillsUnloadSpeed`、弹匣模板 `LoadUnloadModifier` 或任何其它 globals 字段。
- 目标是 SPT `~4.1.0` / 客户端 EFT 0.16.9.5；更新客户端或 SPT 后请先复核反编译公式与字段签名。

## 回滚 / 卸载

1. 把 `config.json` 的 `enabled` 改为 `false` 后重启服务端，或者直接移除 `user\mods\MagLoadProgression\` 目录。
2. 重启服务端并重新进入战局，让客户端重新获取 globals。只改配置而不重启不会生效。
3. 本模组没有改过磁盘 `globals.json`，所以移除后服务端会回到磁盘中的值（其它模组的叠加仍按它们自己的配置生效）。可选删除模组目录中生成的 `report.json`。

## 许可

[MIT](LICENSE) © 2026 白丝小猫娘 <whitesocks_crs@outlook.com>
