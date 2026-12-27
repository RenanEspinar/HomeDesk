using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
namespace HomeDesk;

sealed class MockSocket : WebSocket
{
    public readonly List<JsonElement> Sent=new();
    public bool Reject;
    public override WebSocketCloseStatus? CloseStatus=>null;
    public override string? CloseStatusDescription=>null;
    public override WebSocketState State=>WebSocketState.Open;
    public override string? SubProtocol=>null;
    public override void Dispose(){}
    public override void Abort(){}
    public override Task CloseAsync(WebSocketCloseStatus s,string? d,CancellationToken t)=>Task.CompletedTask;
    public override Task CloseOutputAsync(WebSocketCloseStatus s,string? d,CancellationToken t)=>Task.CompletedTask;
    public override Task SendAsync(ArraySegment<byte> b,WebSocketMessageType m,bool last,CancellationToken t)
    {
        Sent.Add(JsonSerializer.Deserialize<JsonElement>(b.AsSpan()));
        return Task.CompletedTask;
    }
    public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> b,CancellationToken t)
    {
        string reply=Sent.Count switch
        {
            0=>"""{"type":"auth_required"}""",
            1=>Reject ? """{"type":"auth_invalid"}""" : """{"type":"auth_ok"}""",
            _=>"""{"id":1,"type":"result","success":true}"""
        };
        int size=Encoding.UTF8.GetBytes(reply.AsSpan(),b.AsSpan());
        return Task.FromResult(new WebSocketReceiveResult(size,WebSocketMessageType.Text,true));
    }
}