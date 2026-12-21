# NetMod

`NetMod` API 是 MiaoNet 提供的自定义网络协议扩展机制，允许第三方 Mod 使用 MiaoNet 的连接与转发通道在玩家间收发自定义信息。例如如下使用案例：

```csharp
using System;
using System.Collections.Generic;
using Celeste.Mod;
using Celeste.Mod.MiaoNet;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

public readonly struct Mood : IRefBinarySerializable<Mood>
{
    public byte Value { get; }

    public Mood(byte value) => Value = value;
    public void Serialize(ref RefBinaryWriter writer) => writer.Write(Value);
    public static Mood Deserialize(ref RefBinaryReader reader) => new(reader.ReadByte());
}

public sealed class ExampleModule : EverestModule
{
    private readonly Dictionary<int, Mood> peers = new();
    private IDisposable registration = null!;
    private ModProtocol protocol = null!;
    private Mood current;

    public override void Load()
    {
        protocol = new ModProtocol("ExampleMod", version: 1);
        protocol.Define<Mood>(1, (context, message) => peers[context.Sender.ID] = message);
        protocol.PlayerAvailable += player => protocol.Session!.Send(Audience.Player(player.ID), current);
        protocol.PlayerUnavailable += player => peers.Remove(player.ID);
        protocol.Disconnected += _ => peers.Clear();
        registration = MiaoNetModule.Instance.Network.Register(protocol);
    }

    public void SetMood(byte value)
    {
        current = new Mood(value);
        protocol.Session?.Send(Audience.Global, current);
    }

    public override void Unload()
    {
        registration.Dispose();
        peers.Clear();
    }
}
```

## 示例大致工作流程

上面的 Mod 让玩家互相分享 "心情"。`current` 保存自己的 "心情"，`peers` 按玩家 ID 保存其他人的 "心情"。服务端只负责转发消息，不知道你的 Mod 的存在，也不会进行任何保存行为

- 自己改变 "心情"时，调用 `SetMood` 后先更新 `current`，再调用 `Send(Audience.Global, current)` 来通知全服支持该协议的其他玩家（未安装此 Mod 的玩家不会收到消息）
- 收到 "心情" 消息时，`Define<Mood>` 注册的回调会用 `context.Sender.ID` 更新对应玩家的 "心情"。需要访问玩家名称时可以使用 `context.Sender.Info.Name`
- 后加入的玩家收不到之前的广播，所以当 `PlayerAvailable` 触发时，示例都会单独给这位玩家发一次当前 "心情"。连接时已经在线的安装了对应 Mod 的玩家也会触发这个事件。
- 对方离线时，`PlayerUnavailable` 将会移除对应记录。自己离线时，`Disconnected` 会清空所有记录

## 接入自己的 Mod

1. 编译时引用 `MiaoNet.dll`，并在 `everest.yaml` 中声明对 MiaoNet 的依赖
2. 像 `Mood` 一样，为每种消息实现 `IRefBinarySerializable<T>`。`Deserialize` 需要按 `Serialize` 写入的顺序和类型读取字段，并检查收到的值是否符合玩法规则
3. 在 `Load` 中创建 `ModProtocol`，用 `Define<T>` 为每种消息指定 ID 和接收回调，最后调用 `Register`。保存返回的注册对象，在 `Unload` 中调用 `Dispose()` 注销。注册、发送和注销都在游戏主线程进行。
4. 通过 `protocol.Session` 发送消息。每次发送都可以选择不同的目标，只有协议名称和版本都相同的玩家才能收到。

| 目标 | 接收者 |
| --- | --- |
| `Audience.Map` | 同频道、同地图的玩家 |
| `Audience.Channel` | 同频道的玩家 |
| `Audience.Global` | 全服玩家 |
| `Audience.Player(id)` / `Audience.Players(ids)` | 指定的一位或多位玩家，不限频道 |

`Send` 不会调用自己的接收回调。如果希望自己也执行同一段逻辑，可以改用 `Publish`，例如 `session.Publish(Audience.Map, message)` 成功调用后，会在返回前同步调用本地回调，此时 `context.IsLocal` 为 `true`。

## 注意的点

- 协议名称和版本相同，消息定义也要一致。同一协议内，消息类型和 ID 都不能重复。首次注册后不能再添加消息。更改字段格式或重新分配 ID 时，需要更新协议版本
- 任何热加载的 Mod 如果在 MiaoNet 连接时被加载，或者动态地注册 Protocol 会将 MiaoNet 以 “NetMod 变更” 为理由强制断开
- `Session` 只属于一次连接。未连接时 `protocol.Session` 为 `null`。需要额外注意定时器或游戏实体需要延迟执行的场景下中途断开连接或者开了新连接是可能的