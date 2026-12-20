namespace Artillery.Core.Tests;

public class ServerListTests
{
    [Fact]
    public void WhatAServerWritesAGameReads()
    {
        var s = new PublicServer("Olena", "[2a10::1]:20006", 3, false, 9);
        Assert.Equal(s, Assert.Single(ServerList.Read($"[{ServerList.Write(s)}]")));
    }

    [Fact]
    public void JunkIsDropped()
    {
        Assert.Empty(ServerList.Read("<html>waking up</html>"));
        Assert.Empty(ServerList.Read("""[null,{},{"name":"a","address":""},{"name":"a","address":"1.2.3.4:x"}]"""));
    }
}
