using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
namespace DAIRPro;
internal static class SignedGitHubUpdateV2
{
 // The production HttpClient must have AllowAutoRedirect=false. Do not send
 // credentials, cookies or trust any release-supplied arbitrary URL.
 static bool Https(Uri uri)=>uri.IsAbsoluteUri&&uri.Scheme=="https"&&uri.IsDefaultPort&&string.IsNullOrEmpty(uri.UserInfo)&&string.IsNullOrEmpty(uri.Fragment);
 static bool Cdn(Uri uri)=>Https(uri)&&uri.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com";
 static Uri AssetUri(string repository,string tag,string filename)
 {
  if(!ReleaseUpdates.ValidRepository(repository))throw new InvalidDataException("Invalid update repository.");
  string text=tag.StartsWith("v",StringComparison.Ordinal)?tag[1..]:tag;_=SignedReleaseV2.ParseVersion(text);
  if(filename.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '-' or '.'))||filename.Length>120)throw new InvalidDataException("Invalid release asset name.");
  return new Uri($"https://github.com/{repository}/releases/download/{tag}/{filename}");
 }
 static async Task<HttpResponseMessage> OpenAsync(HttpClient client,Uri initial,CancellationToken cancel)
 {
  Uri uri=initial;
  for(int redirects=0;redirects<=3;redirects++)
  {
   using var request=new HttpRequestMessage(HttpMethod.Get,uri);
   request.Headers.UserAgent.ParseAdd("DAIRPro-SignedRelease/2.0");request.Headers.Accept.ParseAdd("application/octet-stream");
   var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false);
   if(response.StatusCode is HttpStatusCode.Found or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect or HttpStatusCode.MovedPermanently)
   {
    var location=response.Headers.Location;response.Dispose();
    if(location==null||!Cdn(location)||redirects==3)throw new InvalidDataException("Untrusted release asset redirect.");
    uri=location;continue;
   }
   if(response.StatusCode!=HttpStatusCode.OK){response.Dispose();throw new HttpRequestException("Release asset unavailable.");}
   return response;
  }
  throw new InvalidDataException("Release asset redirect limit.");
 }
 internal static async Task<SignedReleaseV2> VerifyOfferAsync(HttpClient client,string repository,string tag,string edition,Version current,Version listed,RSA trusted,CancellationToken cancel)
 {
  var uri=AssetUri(repository,tag,SignedReleaseV2.ManifestName(edition,listed));
  using var response=await OpenAsync(client,uri,cancel).ConfigureAwait(false);
  if(response.Content.Headers.ContentLength>SignedReleaseV2.MaximumEnvelope)throw new InvalidDataException("Release manifest too large.");
  using var stream=await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);using var bytes=new MemoryStream();var buffer=new byte[4096];
  while(true){int n=await stream.ReadAsync(buffer.AsMemory(),cancel).ConfigureAwait(false);if(n==0)break;if(bytes.Length+n>SignedReleaseV2.MaximumEnvelope)throw new InvalidDataException("Release manifest too large.");bytes.Write(buffer,0,n);}
  return SignedReleaseV2.Verify(bytes.ToArray(),trusted,edition,current,listed);
 }
 internal static async Task<VerifiedUpdatePackageV2> DownloadStageAsync(HttpClient client,string repository,string tag,SignedReleaseV2 offer,string work,CancellationToken cancel)
 {
  var tagVersion=SignedReleaseV2.ParseVersion(tag.StartsWith("v",StringComparison.Ordinal)?tag[1..]:tag);
  if(tagVersion!=offer.Version)throw new InvalidDataException("Offer tag changed.");
  var uri=AssetUri(repository,tag,offer.Filename);
  using var response=await OpenAsync(client,uri,cancel).ConfigureAwait(false);
  if(response.Content.Headers.ContentLength is long length&&length!=offer.Length)throw new InvalidDataException("Signed archive length mismatch.");
  using var stream=await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
  return await VerifiedUpdatePackageV2.StageAsync(stream,offer,work,cancel).ConfigureAwait(false);
 }
}