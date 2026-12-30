// The engine's web requests, done with the class library.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using Error = UnityEngine.Networking.UnityWebRequest.UnityWebRequestError;
using Method = UnityEngine.Networking.UnityWebRequest.UnityWebRequestMethod;
using Result = UnityEngine.Networking.UnityWebRequest.Result;

namespace VeloxSL.Bridge.Engine
{
    /// <summary>What stands behind the pointers of requests and their handlers.</summary>
    internal static class Web
    {
        /// <summary>What is sent, or what arrived.</summary>
        internal sealed unsafe class Content
        {
            public string Type = "", Path, Error;
            public byte[] Sent;
            public bool Append, RemoveOnAbort, Finished;
            /// <summary>What arrived, where the engine's code can look at it.</summary>
            public byte* Data;
            public int Length;
            private int room;
            private bool gone;
            /// <summary>Set for handlers that take what arrives themselves, on the main thread.</summary>
            public DownloadHandlerScript Script;
            public byte[] Buffer;
            public readonly ConcurrentQueue<byte[]> Arrived = new ConcurrentQueue<byte[]>();
            public void Add(byte[] data, int count)
            {
                lock (this)
                {
                    if (gone) return;
                    if (Length + count > room)
                    {
                        room = Math.Max(room * 2, Length + count);
                        Data = (byte*)(Data == null ? Marshal.AllocHGlobal(room) : Marshal.ReAllocHGlobal((IntPtr)Data, (IntPtr)room));
                    }
                    Marshal.Copy(data, 0, (IntPtr)(Data + Length), count);
                    Length += count;
                }
            }
            public void Free()
            {
                lock (this)
                {
                    if (Data != null) Marshal.FreeHGlobal((IntPtr)Data);
                    gone = true;
                    Data = null;
                    Length = room = 0;
                }
            }
        }
        internal sealed class Request
        {
            public string Url = "", Custom;
            public Method Method;
            public readonly Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), Answer = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Content Up, Down;
            public CertificateHandler Certificates;
            public int Redirects = 32, Timeout;
            public bool Chunked, Continue = true, Quiet, Sent;
#if !V14
            public HttpForcedVersion Version;
#endif
            public long Code;
            public long Uploaded, Downloaded, Expected;
            public volatile Error Error;
            public volatile Result Result;
            /// <summary>Everything arrived. What the main thread has to do for it may still follow.</summary>
            public volatile bool Arrived;
            public volatile bool Stopped, Late;
            public HttpWebRequest Live;
            public UnityWebRequestAsyncOperation Operation;
        }
        private static readonly Dictionary<IntPtr, object> all = new Dictionary<IntPtr, object>();
        private static long last = 0x1000;
        internal static IntPtr New(object of)
        {
            lock (all)
            {
                var number = (IntPtr)(last += 16);
                all[number] = of;
                return number;
            }
        }
        internal static object Of(IntPtr number)
        {
            lock (all) return all.TryGetValue(number, out var of) ? of : throw new ObjectDisposedException("UnityWebRequest");
        }
        internal static void Gone(IntPtr number)
        {
            lock (all) all.Remove(number);
        }
        internal static Request Of(UnityWebRequest request) => (Request)Of(request.m_Ptr);

        private static readonly List<Request> running = new List<Request>();
        internal static UnityWebRequestAsyncOperation Begin(Request r)
        {
            if (r.Sent) throw new InvalidOperationException("UnityWebRequest has already been sent; cannot begin sending the request again");
            r.Sent = true;
            var operation = r.Operation = new UnityWebRequestAsyncOperation();
            running.Add(r);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { Run(r); }
                catch (Exception e) { Failed(r, e); }
                End(r);
            });
            return operation;
        }
        internal static bool Done(AsyncOperation operation) => !(operation is UnityWebRequestAsyncOperation web) || web.webRequest == null || web.webRequest.m_Ptr == IntPtr.Zero || Of(web.webRequest).Result != Result.InProgress;
        internal static float Progress(Request r) => r.Result != Result.InProgress ? 1 : r.Expected > 0 ? Mathf.Clamp01((float)r.Downloaded / r.Expected) : 0;

        private static void Run(Request r)
        {
            if (!Uri.TryCreate(r.Url, UriKind.Absolute, out var uri)) { r.Error = Error.MalformattedUrl; return; }
            if (uri.IsFile)
            {
                var file = uri.LocalPath;
                if (!File.Exists(file)) { r.Error = Error.CannotConnectToHost; return; }
                using (var stream = File.OpenRead(file)) { r.Expected = stream.Length; Receive(r, stream); }
                r.Code = 200;
                return;
            }
            if (uri.Scheme != "http" && uri.Scheme != "https") { r.Error = Error.UnsupportedProtocol; return; }
            var live = (HttpWebRequest)WebRequest.Create(uri);
            live.Method = Name(r);
            live.AllowAutoRedirect = r.Redirects > 0;
            if (r.Redirects > 0) live.MaximumAutomaticRedirections = r.Redirects;
            live.ServicePoint.Expect100Continue = r.Continue && r.Up != null;
            // The engine asks a website more than two things at once.
            if (live.ServicePoint.ConnectionLimit < 32) live.ServicePoint.ConnectionLimit = 32;
            live.Timeout = live.ReadWriteTimeout = r.Timeout > 0 ? r.Timeout : Timeout.Infinite;
#if !V14
            if (r.Version == HttpForcedVersion.HTTP1_0) live.ProtocolVersion = HttpVersion.Version10;
#endif
            live.UserAgent = "UnityPlayer/" + Server.Native.UnityVersion + " (UnityWebRequest/1.0)";
            live.Accept = "*/*";
            live.Headers["X-Unity-Version"] = Server.Native.UnityVersion;
            if (r.Up != null) live.ContentType = r.Up.Type.Length > 0 ? r.Up.Type : "application/octet-stream";
            foreach (var header in r.Headers) Set(live, header.Key, header.Value);
            // With a handler only the handler decides. What plugins told the class library does not count here.
            var certificates = r.Certificates;
            live.ServerCertificateValidationCallback = (_, certificate, __, errors) => certificates?.ValidateCertificateNative(certificate.GetRawCertData()) ?? errors == System.Net.Security.SslPolicyErrors.None;
            // Nobody else uses a connection only somebody's own handler trusted.
            live.ConnectionGroupName = certificates == null ? "UnityWebRequest" : "UnityWebRequest " + r.GetHashCode();
            r.Live = live;
            if (r.Stopped) return;
            // The limit is for everything together.
            using (r.Timeout > 0 ? new Timer(_ => { r.Late = true; live.Abort(); }, null, r.Timeout, Timeout.Infinite) : null)
            {
                if (r.Up != null)
                {
                    using (var from = r.Up.Path != null ? (Stream)File.OpenRead(r.Up.Path) : new MemoryStream(r.Up.Sent))
                    {
                        live.SendChunked = r.Chunked;
                        if (!r.Chunked) live.ContentLength = from.Length;
                        using (var to = live.GetRequestStream())
                        {
                            var part = new byte[16384];
                            for (int count; (count = from.Read(part, 0, part.Length)) > 0; r.Uploaded += count) to.Write(part, 0, count);
                        }
                    }
                }
                else if (r.Method == Method.Post || r.Method == Method.Put) live.ContentLength = 0;
                HttpWebResponse answer;
                try { answer = (HttpWebResponse)live.GetResponse(); }
                // Errors have an answer, too.
                catch (WebException e) when (e.Response is HttpWebResponse error) { answer = error; }
                using (answer)
                {
                    r.Code = (long)answer.StatusCode;
                    foreach (string name in answer.Headers) r.Answer[name] = answer.Headers[name];
                    if (r.Down != null) r.Down.Type = answer.ContentType ?? "";
                    r.Expected = answer.ContentLength;
                    if (r.Code >= 300 && r.Code < 400 && r.Redirects > 0 && r.Answer.ContainsKey("Location")) { r.Error = Error.TooManyRedirects; return; }
                    using (var stream = answer.GetResponseStream()) if (stream != null) Receive(r, stream);
                }
            }
        }
        private static string Name(Request r)
        {
            switch (r.Method)
            {
                case Method.Get: return "GET";
                case Method.Post: return "POST";
                case Method.Put: return "PUT";
                case Method.Head: return "HEAD";
                default: return r.Custom;
            }
        }
        /// <summary>The class library wants some headers in places of their own.</summary>
        private static void Set(HttpWebRequest live, string name, string value)
        {
            switch (name.ToLowerInvariant())
            {
                case "content-type": live.ContentType = value; break;
                case "accept": live.Accept = value; break;
                case "user-agent": live.UserAgent = value; break;
                case "referer": live.Referer = value; break;
                case "host": live.Host = value; break;
                case "content-length": case "connection": case "expect": case "transfer-encoding": break;
                case "date": if (DateTime.TryParse(value, out var date)) live.Date = date; break;
                case "if-modified-since": if (DateTime.TryParse(value, out var since)) live.IfModifiedSince = since; break;
                case "range":
                    var range = value.Substring(value.IndexOf('=') + 1).Split('-');
                    if (range.Length == 2 && long.TryParse(range[0], out var from)) { if (long.TryParse(range[1], out var to)) live.AddRange(from, to); else live.AddRange(from); }
                    break;
                default: live.Headers[name] = value; break;
            }
        }
        private static void Receive(Request r, Stream stream)
        {
            var part = new byte[16384];
            var down = r.Down;
            var file = down?.Path != null ? new FileStream(down.Path, down.Append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read) : null;
            using (file)
            {
                for (int count; (count = stream.Read(part, 0, part.Length)) > 0; r.Downloaded += count)
                {
                    if (r.Stopped) return;
                    if (file != null) file.Write(part, 0, count);
                    else if (down?.Script != null) { var copy = new byte[count]; Buffer.BlockCopy(part, 0, copy, 0, count); down.Arrived.Enqueue(copy); }
                    else down?.Add(part, count);
                }
            }
        }
        private static void Failed(Request r, Exception e)
        {
            if (r.Late) { r.Error = Error.Timeout; return; }
            if (e is IOException || e is UnauthorizedAccessException)
            {
                r.Error = r.Down?.Path != null ? Error.WriteError : Error.FailedToReceiveData;
                return;
            }
            if (!(e is WebException web)) { r.Error = Error.Unknown; Log.Write(Log.Debug, "Web request: " + e); return; }
            switch (web.Status)
            {
                case WebExceptionStatus.NameResolutionFailure: r.Error = Error.CannotResolveHost; break;
                case WebExceptionStatus.ProxyNameResolutionFailure: r.Error = Error.CannotResolveProxy; break;
                case WebExceptionStatus.ConnectFailure: r.Error = Error.CannotConnectToHost; break;
                case WebExceptionStatus.Timeout: r.Error = Error.Timeout; break;
                case WebExceptionStatus.TrustFailure: r.Error = Error.SSLCACertError; break;
                case WebExceptionStatus.SecureChannelFailure: r.Error = Error.SSLCannotConnect; break;
                case WebExceptionStatus.SendFailure: r.Error = Error.FailedToSendData; break;
                case WebExceptionStatus.RequestCanceled: r.Error = Error.Aborted; break;
                case WebExceptionStatus.ProtocolError: r.Error = Error.TooManyRedirects; break;
                default: r.Error = Error.FailedToReceiveData; break;
            }
        }
        private static void End(Request r)
        {
            r.Live = null;
            if (r.Stopped) r.Error = Error.Aborted;
            r.Arrived = true;
            // Plugins can wait for this without letting the server go on, if nothing is left to do on its thread.
            if (r.Down?.Script == null) Settle(r);
        }
        private static void Settle(Request r)
        {
            if (r.Down != null) r.Down.Finished = true;
            r.Result = r.Error == Error.DataProcessingError ? Result.DataProcessingError : r.Error != Error.OK ? Result.ConnectionError : r.Code >= 400 ? Result.ProtocolError : Result.Success;
        }
        internal static void Stop(Request r)
        {
            if (!r.Sent || r.Result != Result.InProgress) return;
            r.Stopped = true;
            r.Live?.Abort();
            r.Error = Error.Aborted;
            r.Result = Result.ConnectionError;
            if (r.Down?.Path != null && r.Down.RemoveOnAbort) try { File.Delete(r.Down.Path); } catch (Exception e) { Log.Write(Log.Debug, e.ToString()); }
        }
        /// <summary>What has to happen on the main thread.</summary>
        public static void Frame()
        {
            for (var i = running.Count - 1; i >= 0; i--)
            {
                var r = running[i];
                var script = r.Down?.Script;
                if (script != null && r.Result == Result.InProgress)
                {
                    try
                    {
                        var ended = r.Arrived;
                        while (r.Error != Error.DataProcessingError && r.Down.Arrived.TryDequeue(out var part))
                        {
                            for (var at = 0; at < part.Length;)
                            {
                                var into = r.Down.Buffer ?? part;
                                var count = Math.Min(into.Length, part.Length - at);
                                if (into != part) Buffer.BlockCopy(part, at, into, 0, count);
                                at += count;
                                if (script.ReceiveData(into, count)) continue;
                                r.Error = Error.DataProcessingError;
                                r.Live?.Abort();
                                break;
                            }
                        }
                        if (r.Error == Error.DataProcessingError || ended)
                        {
                            if (r.Error == Error.OK) script.CompleteContent();
                            Settle(r);
                        }
                    }
                    catch (Exception e) { Debug.LogException(e); r.Error = Error.DataProcessingError; Settle(r); }
                }
                if (r.Result == Result.InProgress) continue;
                running.RemoveAt(i);
                try { r.Operation.InvokeCompletionEvent(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
        public static bool Waiting => running.Count > 0;

        internal static string Text(Error error)
        {
            switch (error)
            {
                case Error.OK: case Error.OKCached: return "No Error";
                case Error.UnsupportedProtocol: return "Unsupported protocol";
                case Error.MalformattedUrl: return "Malformed URL";
                case Error.CannotResolveProxy: return "Cannot resolve proxy";
                case Error.CannotResolveHost: return "Cannot resolve destination host";
                case Error.CannotConnectToHost: return "Cannot connect to destination host";
                case Error.WriteError: return "Failed to write data";
                case Error.Timeout: return "Request timeout";
                case Error.SSLCannotConnect: return "Unable to complete SSL connection";
                case Error.Aborted: return "Request aborted";
                case Error.TooManyRedirects: return "Redirect limit exceeded";
                case Error.FailedToSendData: return "Failed to send data";
                case Error.FailedToReceiveData: return "Failed to receive data";
                case Error.SSLCertificateError: case Error.SSLCACertError: return "SSL CA certificate error";
                case Error.RedirectLimitInvalid: return "Redirect limit is invalid";
                case Error.CannotModifyRequest: return "Cannot modify request at this time";
                case Error.HeaderNameContainsInvalidCharacters: return "Header name contains invalid characters";
                case Error.HeaderValueContainsInvalidCharacters: return "Header value contains invalid characters";
                case Error.CannotOverrideSystemHeaders: return "Cannot override system-specified headers";
                case Error.AlreadySent: return "Request has already been sent";
                case Error.InvalidMethod: return "Invalid HTTP Method";
                case Error.DataProcessingError: return "Data processing error, see Download Handler error";
                default: return "Unknown Error";
            }
        }
        /// <summary>"NotFound" is "Not Found".</summary>
        internal static string Status(long code)
        {
            if (code == 429) return "Too Many Requests";
            var name = ((HttpStatusCode)code).ToString();
            if (name.Length < 3 || char.IsDigit(name[0])) return code == 200 ? "OK" : "Unknown";
            var text = new StringBuilder();
            for (var i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && char.IsLower(name[i - 1])) text.Append(' ');
                text.Append(name[i]);
            }
            return text.ToString();
        }
        /// <summary>Whether a name or a value of a header would end it early.</summary>
        internal static bool Clean(string text, bool name)
        {
            foreach (var c in text) if (c < ' ' && c != '\t' || c == 127 || name && (c <= ' ' || c > 126 || c == ':')) return false;
            return true;
        }
    }

    [On(typeof(UnityWebRequest))]
    internal static class WebRequestPatches
    {
        [Replace] static string GetWebErrorString(Error err) => Web.Text(err);
        [Replace] static string GetHTTPStatusString(long responseCode) => Web.Status(responseCode);
        [Replace] static void ClearCookieCache(string domain, string path) { }
        [Replace] static IntPtr Create() => Web.New(new Web.Request());
        [Replace] static void Release(UnityWebRequest self) => Web.Gone(self.m_Ptr);
        [Replace] static UnityWebRequestAsyncOperation BeginWebRequest(UnityWebRequest self) => Web.Begin(Web.Of(self));
        [Replace] static void Abort(UnityWebRequest self) => Web.Stop(Web.Of(self));
        [Replace] static Error SetMethod(UnityWebRequest self, Method methodType) => Change(self, r => { r.Method = methodType; r.Custom = null; });
        [Replace] static Error SetCustomMethod(UnityWebRequest self, string customMethodName)
        {
            if (string.IsNullOrEmpty(customMethodName) || !Web.Clean(customMethodName, true)) return Error.InvalidMethod;
            return Change(self, r => { r.Method = Method.Custom; r.Custom = customMethodName; });
        }
        [Replace] static Method GetMethod(UnityWebRequest self) => Web.Of(self).Method;
        [Replace] static string GetCustomMethod(UnityWebRequest self) => Web.Of(self).Custom;
        [Replace] static Error GetError(UnityWebRequest self) => Web.Of(self).Error;
        [Replace] static bool get_use100Continue(UnityWebRequest self) => Web.Of(self).Continue;
        [Replace] static void set_use100Continue(UnityWebRequest self, bool value) => Web.Of(self).Continue = value;
        [Replace] static string GetUrl(UnityWebRequest self) => Web.Of(self).Url;
        [Replace] static Error SetUrl(UnityWebRequest self, string url) => Change(self, r => r.Url = url ?? "");
        [Replace] static long get_responseCode(UnityWebRequest self) => Web.Of(self).Code;
        [Replace] static float GetUploadProgress(UnityWebRequest self) { var r = Web.Of(self); return r.Up?.Sent == null || r.Up.Sent.Length == 0 ? r.Code > 0 ? 1 : 0 : Mathf.Clamp01((float)r.Uploaded / r.Up.Sent.Length); }
        [Replace] static bool IsExecuting(UnityWebRequest self) { var r = Web.Of(self); return r.Sent && r.Result == Result.InProgress; }
        [Replace] static bool get_isModifiable(UnityWebRequest self) => !Web.Of(self).Sent;
        [Replace] static Result get_result(UnityWebRequest self) => Web.Of(self).Result;
        [Replace] static float GetDownloadProgress(UnityWebRequest self) => Web.Progress(Web.Of(self));
        [Replace] static ulong get_uploadedBytes(UnityWebRequest self) => (ulong)Web.Of(self).Uploaded;
        [Replace] static ulong get_downloadedBytes(UnityWebRequest self) => (ulong)Web.Of(self).Downloaded;
        [Replace] static int GetRedirectLimit(UnityWebRequest self) => Web.Of(self).Redirects;
        [Replace] static void SetRedirectLimitFromScripting(UnityWebRequest self, int limit) => Web.Of(self).Redirects = limit;
        [Replace] static bool GetChunked(UnityWebRequest self) => Web.Of(self).Chunked;
        [Replace] static Error SetChunked(UnityWebRequest self, bool chunked) => Change(self, r => r.Chunked = chunked);
        [Replace] static string GetRequestHeader(UnityWebRequest self, string name) => Web.Of(self).Headers.TryGetValue(name, out var value) ? value : null;
        [Replace] static Error InternalSetRequestHeader(UnityWebRequest self, string name, string value)
        {
            if (!Web.Clean(name, true)) return Error.HeaderNameContainsInvalidCharacters;
            if (!Web.Clean(value, false)) return Error.HeaderValueContainsInvalidCharacters;
            return Change(self, r => r.Headers[name] = value);
        }
        [Replace] static string GetResponseHeader(UnityWebRequest self, string name) => Web.Of(self).Answer.TryGetValue(name, out var value) ? value : null;
        [Replace] static string[] GetResponseHeaderKeys(UnityWebRequest self) { var answer = Web.Of(self).Answer; var names = new string[answer.Count]; answer.Keys.CopyTo(names, 0); return names; }
        [Replace] static Error SetUploadHandler(UnityWebRequest self, UploadHandler uh) => Change(self, r => r.Up = uh == null ? null : (Web.Content)Web.Of(uh.m_Ptr));
        [Replace] static Error SetDownloadHandler(UnityWebRequest self, DownloadHandler dh) => Change(self, r => r.Down = dh == null ? null : (Web.Content)Web.Of(dh.m_Ptr));
        [Replace] static Error SetCertificateHandler(UnityWebRequest self, CertificateHandler ch) => Change(self, r => r.Certificates = ch);
        [Replace] static int GetTimeoutMsec(UnityWebRequest self) => Web.Of(self).Timeout;
        [Replace] static Error SetTimeoutMsec(UnityWebRequest self, int timeout) => Change(self, r => r.Timeout = timeout);
        [Replace] static bool GetSuppressErrorsToConsole(UnityWebRequest self) => Web.Of(self).Quiet;
        [Replace] static Error SetSuppressErrorsToConsole(UnityWebRequest self, bool suppress) => Change(self, r => r.Quiet = suppress);
#if !V14
        [Replace, Optional] static HttpForcedVersion GetHttpForcedVersion(UnityWebRequest self) => Web.Of(self).Version;
        [Replace, Optional] static Error SetHttpForcedVersion(UnityWebRequest self, HttpForcedVersion version) => Change(self, r => r.Version = version);
#endif
        private static Error Change(UnityWebRequest self, Action<Web.Request> change)
        {
            var r = Web.Of(self);
            if (r.Sent) return Error.AlreadySent;
            change(r);
            return Error.OK;
        }
    }
    [On(typeof(DownloadHandler))]
    internal static unsafe class DownloadPatches
    {
        internal static Web.Content Of(DownloadHandler self) => (Web.Content)Web.Of(self.m_Ptr);
        [Replace] static void ReleaseFromScripting(DownloadHandler self) { Of(self).Free(); Web.Gone(self.m_Ptr); }
        [Replace] static bool IsDone(DownloadHandler self) => Of(self).Finished;
        [Replace] static string GetErrorMsg(DownloadHandler self) => Of(self).Error;
        [Replace] static string GetContentType(DownloadHandler self) => Of(self).Type;
        [Replace] static byte* InternalGetByteArray(DownloadHandler dh, out int length)
        {
            var content = Of(dh);
            lock (content)
            {
                length = content.Length;
                return content.Data;
            }
        }
    }
    [On(typeof(DownloadHandlerBuffer))]
    internal static class DownloadBufferPatches { [Replace] static IntPtr Create(DownloadHandlerBuffer obj) => Web.New(new Web.Content()); }
    [On(typeof(DownloadHandlerScript))]
    internal static class DownloadScriptPatches
    {
        [Replace] static IntPtr Create(DownloadHandlerScript obj) => Web.New(new Web.Content { Script = obj });
        [Replace] static IntPtr CreatePreallocated(DownloadHandlerScript obj, byte[] preallocatedBuffer) => Web.New(new Web.Content { Script = obj, Buffer = preallocatedBuffer });
    }
    [On(typeof(DownloadHandlerFile))]
    internal static class DownloadFilePatches
    {
        [Replace] static IntPtr Create(DownloadHandlerFile obj, string path, bool append)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(folder);
            return Web.New(new Web.Content { Path = Path.GetFullPath(path), Append = append });
        }
        [Replace] static bool get_removeFileOnAbort(DownloadHandlerFile self) => DownloadPatches.Of(self).RemoveOnAbort;
        [Replace] static void set_removeFileOnAbort(DownloadHandlerFile self, bool value) => DownloadPatches.Of(self).RemoveOnAbort = value;
    }
    [On(typeof(UploadHandler))]
    internal static class UploadPatches
    {
        private static Web.Content Of(UploadHandler self) => (Web.Content)Web.Of(self.m_Ptr);
        [Replace] static void ReleaseFromScripting(UploadHandler self) => Web.Gone(self.m_Ptr);
        [Replace] static string InternalGetContentType(UploadHandler self) => Of(self).Type;
        [Replace] static void InternalSetContentType(UploadHandler self, string newContentType) => Of(self).Type = newContentType ?? "";
        [Replace] static float InternalGetProgress(UploadHandler self) => Of(self).Finished ? 1 : 0;
    }
    [On(typeof(UploadHandlerRaw))]
    internal static unsafe class UploadRawPatches
    {
        [Replace] static IntPtr Create(UploadHandlerRaw self, byte* data, int dataLength)
        {
            var copy = new byte[dataLength];
            if (dataLength > 0) Marshal.Copy((IntPtr)data, copy, 0, dataLength);
            return Web.New(new Web.Content { Sent = copy, Type = "application/octet-stream" });
        }
    }
    [On(typeof(UploadHandlerFile))]
    internal static class UploadFilePatches { [Replace] static IntPtr Create(UploadHandlerFile self, string filePath) => Web.New(new Web.Content { Path = filePath, Type = "application/octet-stream" }); }
    [On(typeof(CertificateHandler))]
    internal static class CertificatePatches
    {
        [Replace] static IntPtr Create(CertificateHandler obj) => Web.New(obj);
        [Replace] static void ReleaseFromScripting(CertificateHandler self) => Web.Gone(self.m_Ptr);
    }

    [On(typeof(AsyncOperation))]
    internal static class OperationPatches
    {
        [Replace] static bool get_isDone(AsyncOperation self) => Web.Done(self);
        [Replace] static float get_progress(AsyncOperation self) => self is UnityWebRequestAsyncOperation web && web.webRequest != null && web.webRequest.m_Ptr != IntPtr.Zero ? Web.Progress(Web.Of(web.webRequest)) : 1;
        [Replace] static int get_priority(AsyncOperation self) => 0;
        [Replace] static void set_priority(AsyncOperation self, int value) { }
        [Replace] static bool get_allowSceneActivation(AsyncOperation self) => true;
        [Replace] static void set_allowSceneActivation(AsyncOperation self, bool value) { }
        [Replace] static void InternalDestroy(IntPtr ptr) { }
    }
}
