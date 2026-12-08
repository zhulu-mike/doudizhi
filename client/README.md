# 斗地主 Unity 客户端

对应需求：`docs/客户端需求文档.md`；通信协议：服务端协议 v1（Match Data opcode 1–13 + 大厅 RPC）。

## 打开工程

1. 使用团结引擎（Tuanjie）`2022.3.62t15` 打开本目录 `client/`：
   `D:\Tuanjie\Editor\2022.3.62t15\Editor\Tuanjie.exe`。
2. 首次导入会通过 Git URL 拉取 `com.heroiclabs.nakama-unity` v3.20.0，并安装 `com.unity.nuget.newtonsoft-json` 3.2.1，请保持网络可用。
3. 首次加载时编辑器脚本会自动创建 `Assets/Scenes/Main.unity`，挂载 `GameBootstrap`，并写入 Build Settings。
   也可以手动执行菜单 **Doudizhu → Setup Scene**。
4. 打开 `Assets/Scenes/Main.unity`，点击 Play。

## 构建 Windows 包

编辑器菜单：**Doudizhu → Build Windows x64**，产物为 `Builds/Windows/Doudizhu.exe`。

命令行（先清除 `http_proxy` / `HTTP_PROXY`，否则团结引擎构建系统可能卡住）：

```bat
"D:\Tuanjie\Editor\2022.3.62t15\Editor\Tuanjie.exe" -batchmode -quit ^
  -projectPath "D:\my\code\doudizhu\client" ^
  -executeMethod Doudizhu.Editor.DoudizhuBuild.BuildWindowsCommandLine ^
  -output "D:\my\code\doudizhu\client\Builds\Windows\Doudizhu.exe"
```

> 命令行运行要求本机团结引擎许可证已激活（在团结 Hub 登录账号）。

## 服务器地址

默认连接：

- URL：`http://127.0.0.1`
- 端口：`7350`
- Server Key：`defaultkey`

在场景中的 `GameBootstrap` 物体 Inspector 上可直接修改 `Server Url / Server Port / Server Key`。
请先启动 `server/` 对应的 Nakama docker-compose 环境。

## 玩法流程

- 首次启动自动 Device Auth 注册/登录（deviceId 持久化在 `PlayerPrefs["ddz_device_id"]`），失败最多重试 3 次。
- 大厅：快速开始（Nakama Matchmaker，3 人）、创建房间（底分 100）、输入 6 位房间码加入、金币排行榜。
- 房间：三个座位、准备/取消准备，全部准备后服务端自动开局。
- 对局：点选/取消手牌、出牌/不出/提示/重选；本地牌型预校验；结算弹窗支持再来一局。
- 断线后自动重连并重新加入原 Match，由服务端 SNAPSHOT 恢复现场。

## 代码结构

```
Assets/Scripts/Protocol/  OpCodes、Messages、Card、CardPattern（含提示枚举）
Assets/Scripts/Net/       NakamaService（登录/RPC/匹配/Match/重连）
Assets/Scripts/UI/        UIFactory、LoginView、LobbyView、RoomView、GameView、SettleDialog
Assets/Scripts/           GameBootstrap（总流程）
Assets/Editor/            ProjectSetup（场景自动生成）
```

所有 UI 在运行时用 uGUI 代码创建，不依赖 Prefab、图片或音频资源。

## 注意

本工程在无 Unity 的机器上编写，未执行 Unity 编译与运行验证。首次打开后请重点确认：

1. Package Manager 成功拉取 Nakama v3.20.0 与 Newtonsoft JSON。
2. Console 无编译错误。
3. 场景已生成且 `GameBootstrap` 存在，Build Settings 首项为 `Assets/Scenes/Main.unity`。
4. 服务器启动后能完成自动登录、匹配/房间、发牌与出牌流程。
