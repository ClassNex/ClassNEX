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

### Windows 发布签名

`26wNNx_Alpha` 标签发布预发布版；不带 `_Alpha` 的 `26wNNx` 标签发布正式版。两个渠道均由 Actions 给启动器和客户端签名、加时间戳、生成并复核清单，再把 ZIP 上传到 GitHub Releases。普通推送不发版；手动打包留空 `release_tag` 时只生成未签名测试产物。

没有设置仓库变量 `WINDOWS_PUBLISHER_SUBJECT` 时，每次发布使用一次性的自签名代码签名证书。私钥不可导出，签完即删除；只在临时 Windows 运行器上信任公钥以校验签名，用户不必安装证书。发布页提供证书指纹与 ZIP 的 SHA-256。自签名不代表发布者身份已获第三方验证，也不会消除 Windows 安全提示。

配置了 `WINDOWS_PUBLISHER_SUBJECT` 后，两类发布都必须使用下述公开签名流程；公开签名失败不会自动降级为自签名，也不会上传未签名文件。

首次启用需要仓库和 Azure 管理员完成以下配置；仅合入工作流并不会创建身份，也不会签发证书：

1. 保护 `26w*` 标签：用已启用的规则限制创建、更新、删除。只给授权维护者创建例外；禁止更新、删除的规则不要复用创建例外。发行前审核将要打标签的**确切提交**，包括两个工作流和校验脚本；不能把新标签指向无此签名门禁的旧提交。签名工作流用相对路径随标签固定，预览分支无须合入 `main`。手动恢复使用派发提交的策略，不执行旧标签中的签名或验签脚本；仅在 `main` 具备本策略时使用此恢复入口。
2. 使用已完成身份审核的 Azure Artifact Signing **Public Trust** 证书配置。先核对 Microsoft 的[申请资格与开通步骤](https://learn.microsoft.com/azure/artifact-signing/quickstart)。给专用 Microsoft Entra 应用或托管身份仅授予该**证书配置**范围的 `Artifact Signing Certificate Profile Signer`，不授权整个订阅；私钥不导出、不上传 PFX。
3. 创建 GitHub Environment `windows-signing`，只放行受保护的 `26w*` 标签和用于恢复的 `main`；配置独立审核人、禁止自行批准和管理员绕过。审核人同时核对提交和请求签名的工作流，而非只看任务名称。OIDC 颁发者为 `https://token.actions.githubusercontent.com`、受众为 `api://AzureADTokenExchange`，Azure 联合身份必须绑定本仓库的这个环境，不能信任整个组织或普通分支。如按工作流限定身份，将 `job_workflow_ref` 纳入 `sub`，匹配 `ClassNex/ClassNEX/.github/workflows/sign-windows.yml@refs/tags/<获准标签>`（恢复单独匹配 `refs/heads/main`）；按仓库实际名称或不可变 ID 核对完整 claim。环境审批与标签保护不可用 YAML 中的检查替代。
4. Environment 的 Actions **Variables**：`AZURE_CLIENT_ID`、`AZURE_TENANT_ID`、`AZURE_SUBSCRIPTION_ID`、`ARTIFACT_SIGNING_ENDPOINT`（账户所在区域的 HTTPS 端点）、`ARTIFACT_SIGNING_ACCOUNT`、`ARTIFACT_SIGNING_PROFILE`、`WINDOWS_SIGNING_PROFILE_OID`（此 Public Trust 配置[专属的 EKU](https://learn.microsoft.com/azure/artifact-signing/concept-certificate-management#certificate-profile-eku)，不是服务的公共 OID）。仓库级 Variable `WINDOWS_PUBLISHER_SUBJECT` 必须是经独立核准的 Windows `SignerCertificate.Subject` 完整 DN，含大小写和顺序，供签名与打包两侧核对；不要从本次候选包自动取值，也不要设置同名 Environment 覆盖。以上均不需要 Azure 客户端密码、个人 GitHub 令牌或证书文件。

只推送明确获准的新版本标签。恢复只能从 `main` 派发、指定已存在且属于派发提交历史的未发布标签，使用相同的签名策略。不要用“重新运行”覆盖已有 Release。

仓库保留客户端、集控服务端、构建和发布所需文件与许可证。用户数据、部署配置、内部记录、测试资料和本地产物不入库。

ClassNEX 由 LING 与 Washiyin 开发，感谢所有贡献者。项目使用 [GPL-3.0](LICENSE)；第三方许可随对应组件保留。
