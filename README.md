# profiteer-helper

国服 Dalamud 插件。统一查询 Universalis 上的陆行鸟、莫古力、猫小胖和豆豆柴，按同品质最低竞争单价减 1 金定价。最低单价默认 1 金。查询不完整、无报价或建议价低于最低单价时跳过。行情时间取自 Universalis 的玩家上传记录。

## 使用

- **Preview 预览**读取所选雇员的在售物品，显示当前单价、建议价、最低价来源服和行情更新时间。
- **Apply 改价**可直接点。它重新查询四区并提交目标价，目标价高于原价时也会改价。
- **新上架时自动填价**在你右键物品选择「在市场上出售」后查询四区并写入单价框。核对单价后由你点游戏里的「确定」。此复选框默认关闭。

游戏内输入 **/profiteer** 打开插件窗口。批量预览和改价需要位于角色主世界，打开召唤铃的雇员列表，并启用带有调价桥接协议 v1 的 [AutoRetainer-CN](https://github.com/endfish/AutoRetainer-CN)。启动批量任务前让 AutoRetainer 的调度和 MultiMode 保持空闲。手动上架填价可独立使用。

## GitHub 发布和跨电脑安装

把本目录作为 GitHub 仓库根目录。推送正式版本标签（例如 **v1.0.0**）后，GitHub Actions 会测试、编译，然后在 Release 附上 **latest.zip** 和 **repo.json**。

把下面的地址添加到 **/xlsettings → 实验性 → 自定义插件仓库**，再到 **/xlplugins** 搜索 **profiteer-helper**。仓库及 Release 文件需要能被 Dalamud 无账号访问。后续发布新标签时，继续使用同一个仓库地址。

    https://github.com/<你的GitHub用户名>/profiteer-helper/releases/latest/download/repo.json

## 本地构建

需要 .NET 10 SDK 和国服 Dalamud API 15。默认读取 **%AppData%\XIVLauncherCN\addon\Hooks\dev**，也可通过 **DALAMUD_HOME** 指定包含 **Dalamud.dll** 的目录。GitHub Actions 使用固定版本的国服 Dalamud 引用程序集。

    dotnet build profiteer-helper.csproj -c Release
    dotnet test tests/ProfiteerHelper.Tests/ProfiteerHelper.Tests.csproj -c Release
    pwsh -File scripts/Package.ps1 -Tag v1.0.0 -Repository <用户名>/profiteer-helper

本地打包输出在 **dist/v1.0.0**。添加本地构建的 DLL 到 Dalamud 的 **Dev Plugin Locations** 可以测试。客户端更新后应核对上架窗口识别、预览和实际改价的行为。

构建基于 [RetainerRepricerCN](https://github.com/endfish/RetainerRepricerCN/tree/f89a3909e7ce266757741f0bb86ec4c3e77f8e9f) 的雇员遍历与改价逻辑。保留原项目的 [MIT 许可](LICENSE) 和 [第三方归属说明](THIRD_PARTY_NOTICES.md)。
