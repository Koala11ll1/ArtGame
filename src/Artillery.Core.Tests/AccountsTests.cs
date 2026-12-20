namespace Artillery.Core.Tests;

public class AccountsTests
{
    [Fact]
    public void ReadsAProfile()
    {
        var r = AccountReply.Read("""
            {"token":"t","me":{"id":1,"nick":"Olena","email":"a@x.com","gameKey":"5","seconds":60,"achievements":{"win":1},
             "friends":[{"id":2,"nick":"Petro","state":"friend","online":true,"unread":3,"seconds":9}]}}
            """)!;
        Assert.Equal(("t", "Olena", 1.0, 3), (r.Token, r.Me!.Nick, r.Me.Achievements["win"], r.Me.Friends[0].Unread));
    }

    [Theory]
    [InlineData("<html>waking</html>")] [InlineData("""{"me":{"id":1}}""")]
    public void JunkIsNotAnAnswer(string json) => Assert.Null(AccountReply.Read(json));
}
