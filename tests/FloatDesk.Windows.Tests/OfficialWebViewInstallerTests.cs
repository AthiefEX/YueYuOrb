using System.Net;
using System.Net.Http;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class OfficialWebViewInstallerTests
{
    [Fact]
    public async Task RejectsUnsignedDownloadedFileAndRemovesOnlyItsTemporaryFile()
    {
        using var http=new HttpClient(new Payload());
        string? inspected=null;
        var installer=new OfficialWebViewInstaller(http,(path,_)=>{inspected=path;return Task.FromResult(false);});
        var error=await Assert.ThrowsAsync<EnvironmentRepairException>(()=>installer.InstallAsync(CancellationToken.None));
        Assert.Equal("InstallerSignatureRejected",error.Code);
        Assert.NotNull(inspected);Assert.False(File.Exists(inspected));
    }
    private sealed class Payload : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent([77,90,0,0]),RequestMessage=request});
    }
}
