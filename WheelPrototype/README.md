# 工作站轮盘原型

双击 `Workstation-v2.exe`。如果旧版 `Wheel.exe` 或 `Workstation.exe` 仍在运行，先通过托盘菜单退出旧版以释放热键。

从轮盘选择 `5` 或 `Enter`，或者双击托盘图标，打开工作站。左侧可切换「主页」与「设置」。主页可添加、编辑、完成、重新打开和删除。通过「新建待办」或编辑页可设置事件名称、优先级、可选的截止时间和备注。修改会即时同步到桌面组件。数据保存在 `%LOCALAPPDATA%\Workstation\tasks.xml`。

在主页点击「显示桌面待办」，拖动桌面组件的标题栏定位，再点「锁定桌面位置」。解锁后单击桌面任务可打开工作站的任务详情编辑页。工作站记住组件位置和锁定状态。

- 按住 Ctrl 和 Esc 下方的键呼出。轮盘以光标为中心，靠近屏幕边缘时向内调整。
- 用鼠标、方向键、主键盘数字或小键盘选择。上和左可以组合为左上，松开方向键后保留选择。
- 使用键盘选择后，鼠标移动不会覆盖它。Backspace 清空选择，同时恢复两种输入方式。
- 任意一颗触发键松开时提交一次。按 Esc 或在没有选择时松开会取消。
- 八个方向用托盘通知演示触发结果。Windows 可能按通知设置隐藏托盘通知。

原型暂用固定快捷键。轮盘显示时会激活窗口以接收键盘选择，失去焦点时取消。全屏和多屏体验需要实机试用。

在本目录用 PowerShell 重新编译：

```powershell
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /codepage:65001 /target:winexe /optimize+ /r:System.Xml.Linq.dll /out:Workstation-v2.exe Wheel.cs Workstation.cs
```
