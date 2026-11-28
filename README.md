# ClassNEX

ClassNEX 是面向初高中教室的 Windows 桌面课表。桌面浮窗显示当前课程、剩余时间和下一节安排；从系统托盘可打开应用设置、编辑课表档案和调整组件。

## 客户端源码

| 项目 | 职责 |
| --- | --- |
| [ClassNex](src/ClassNex/) | 桌面入口、浮窗、档案、首次设置和托盘 |
| [ClassNex.Core](src/ClassNex.Core/) | 课表、设置、时间与公共接口 |
| [ClassNex.WinUI](src/ClassNex.WinUI/) | 原生 WinUI 3 设置界面 |
| [ClassNex.Notification.Service](src/ClassNex.Notification.Service/) | 课堂提醒的调度和投递 |
| [ClassNex.Plugin](src/ClassNex.Plugin/) | 插件发现与生命周期 |
| [ClassNex.AI](src/ClassNex.AI/) | NEX Intelligence 客户端 |
| [ClassNex.Launcher](src/ClassNex.Launcher/) | Windows 便携版启动器 |

集控服务端在 [ClassNex.Central](src/ClassNex.Central/)，包含 ASP.NET Core 服务和集控网页。

## 构建与运行

在 Windows 上安装 .NET 10 SDK。运行非自包含的调试版时，需要与项目匹配的 Windows App Runtime。

```powershell
dotnet restore ClassNex.sln
dotnet build src/ClassNex/ClassNex.csproj -c Debug -t:Rebuild
dotnet run --project src/ClassNex/ClassNex.csproj --no-build
```

每次分支推送和 PR 都通过 GitHub Actions 构建桌面与集控服务端。`26w*` 版本标签走独立的打包、校验与发布流程；普通提交不会创建 Release。

仓库保留客户端、集控服务端、构建和发布所需文件与许可证。用户数据、部署配置、内部记录、测试资料和本地产物不入库。

ClassNEX 由 LING 与 Washiyin 开发，感谢所有贡献者。项目使用 [GPL-3.0](LICENSE)；第三方许可随对应组件保留。
