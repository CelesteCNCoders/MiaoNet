# MiaoNet 服务端 HTTP 接口

服务端开放了额外的 `Http` 接口, 监听地址读取自配置 `MiaoServer:Http:ListenerPrefix`(默认 `http://localhost:21474/`). 没有任何认证, 建议仅暴露在受信任的网络或进行反向代理等. 未注册的端口会返回 `404 Not Found`. `Debug` 构建下返回的 `JSON` 将会缩进.  
不过需要注意的, 就如项目一样, 这些接口也不稳定, 不保证任何形式的兼容性.

## `/status`

返回在线连接数以及各频道的情况, 不限制请求方法. 成功时返回 `200 OK` 以及这样的 JSON:

```json
{
  "PlayersCount": 2,
  "TickRate": 60,
  "CrossRoomTickRate": 10,
  "Channels": [
    {
      "ID": 0,
      "Name": "main",
      "IsPrivate": false,
      "Players": [
        {
          "ID": 5,
          "Name": "wheat",
          "Location": "Celeste/LostLevels A intro-00-past"
        }
      ]
    }
  ]
}
```

`Location` 的内容不透明, 不建议尝试解析它.

## `/tickrate`

服务端启动时从 `MiaoServer:Network:TickRate` 读取客户端常规玩家发帧频率，范围为 1 到 60 Hz，默认值为 60。配置不热重载，服务端重启后生效。运行期间可使用 `PUT /tickrate?rate=5` 即时调整；`rate` 必须是 1 到 60 之间的整数。即时调整对在线和后续加入的客户端生效，可通过 `/status` 的 `TickRate` 查看。冻结开始和结束时客户端仍会立即发帧。

成功返回 `204 No Content`，参数缺失或无效返回 `400 Bad Request`，其他请求方法返回 `405 Method Not Allowed`。

## `/crossroomtickrate`

`CrossRoomTickRate` 控制服务端向同地图异房间玩家和调试地图观察者转发合并帧的频率，不改变客户端发帧频率。服务端启动时从 `MiaoServer:Network:CrossRoomTickRate` 读取，默认值为 10 Hz。运行期间可使用 `PUT /crossroomtickrate?rate=15` 即时调整，`rate` 必须是 1 到 60 之间的整数。`/status` 的 `CrossRoomTickRate` 返回当前设定值，重启后恢复配置文件中的值。采样周期按最接近的整数毫秒计算。

同房间的玩家始终按原频率接收更新。玩家进入地图或切换房间后，与其他玩家之间的帧暂时按原频率双向转发，直到下一个采样周期。`CrossRoomTickRate` 大于或等于 `TickRate` 时，同地图玩家均按原频率接收更新。

成功返回 `204 No Content`，参数缺失或无效返回 `400 Bad Request`，其他请求方法返回 `405 Method Not Allowed`。

## `/player`

暂时只接受 `DELETE`, 用于踢出玩家, 其它方法返回 `405 Method Not Allowed`. 查询参数:

- `reason`: 必需, 会作为原因发送给客户端
- `cid`: 连接 ID, 只踢出这一个连接
- `aid`: 认证 ID(论坛账号 ID), 踢出该 ID 下的所有连接

`cid` 与 `aid` 需要有其一, 参数异常时返回 `400 Bad Request`, 指定的 `cid` 不在线返回 `404 Not Found`, 其余情况返回 `204 No Content`.

## `/announce`

广播一条服务端聊天消息, 不限制请求方法. 查询参数 `msg` 为空或者纯空白返回 `400 Bad Request`, 否则返回 `204 No Content`.

## `/gc`

立即执行一次阻塞的压缩 Full GC 并等待 finalizer 结束, 不限制请求方法, 总是返回 `204 No Content`.

## `/metrics`

返回在线连接数, 累计的网络指标以及 GC 数据等, 不限制请求方法. 成功时返回 `200 OK` 以及如下 `JSON`:

```json
{
  "OnlinePlayersCount": 2,
  "Metrics": {
    "TcpUploadByBytes": 821980,
    "TcpDownloadByBytes": 1658598,
    "TcpUploadByPackets": 25844,
    "TcpDownloadByPackets": 35463,
    "SessionsCount": 6
  },
  "GC": {
    "TotalAllocatedBytes": 66472352,
    "TotalMemory": 8118432,
    "TotalPauseDuration": "00:00:00.0165670"
  }
}
```
