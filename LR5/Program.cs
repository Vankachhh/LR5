using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace FileStorage
{
    class Program
    {
        private static readonly string Root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "upload-dir");

        static void Main()
        {
            Directory.CreateDirectory(Root);

            HttpListener listener = new HttpListener();
            listener.Prefixes.Add("http://localhost:8080/");
            listener.Start();

            Console.WriteLine("Сервер запущен: http://localhost:8080");
            Console.WriteLine("Для остановки нажми Ctrl + C\n");

            while (true)
            {
                var context = listener.GetContext();
                ThreadPool.QueueUserWorkItem(HandleRequest, context);
            }
        }

        static void HandleRequest(object state)
        {
            var ctx = (HttpListenerContext)state;
            var req = ctx.Request;
            var resp = ctx.Response;
            string path = GetFullPath(req.Url.AbsolutePath);

            try
            {
                switch (req.HttpMethod)
                {
                    case "GET":
                        if (Directory.Exists(path))
                            SendDirectoryList(resp, path);
                        else if (File.Exists(path))
                            SendFile(resp, path);
                        else
                            resp.StatusCode = 404;
                        break;

                    case "PUT":
                        string copyFrom = req.Headers["X-Copy-From"];
                        if (!string.IsNullOrEmpty(copyFrom))
                            CopyFile(copyFrom, path, resp);
                        else
                            UploadFile(req, path, resp);
                        break;

                    case "DELETE":
                        DeleteItem(path, resp);
                        break;

                    case "HEAD":
                        HeadFile(path, resp);
                        break;

                    default:
                        resp.StatusCode = 405;
                        break;
                }
            }
            catch
            {
                resp.StatusCode = 500;
            }
            finally
            {
                resp.Close();
            }
        }

        static string GetFullPath(string urlPath)
        {
            string decoded = Uri.UnescapeDataString(urlPath.TrimStart('/'));
            string fullPath = Path.Combine(Root, decoded);

            if (!fullPath.StartsWith(Root, StringComparison.OrdinalIgnoreCase))
                throw new Exception("Access denied");

            return fullPath;
        }

        static void UploadFile(HttpListenerRequest req, string path, HttpListenerResponse resp)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var fs = new FileStream(path, FileMode.Create))
            {
                req.InputStream.CopyTo(fs);
            }
            resp.StatusCode = 201; // Created
        }

        static void CopyFile(string copyFromHeader, string targetPath, HttpListenerResponse resp)
        {
            string sourcePath = GetFullPath(copyFromHeader);
            if (!File.Exists(sourcePath))
            {
                resp.StatusCode = 404;
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
            File.Copy(sourcePath, targetPath, overwrite: true);
            resp.StatusCode = 201;
        }

        static void SendFile(HttpListenerResponse resp, string path)
        {
            byte[] data = File.ReadAllBytes(path);
            resp.ContentType = GetContentType(path);
            resp.ContentLength64 = data.Length;
            resp.OutputStream.Write(data, 0, data.Length);
        }

        static void SendDirectoryList(HttpListenerResponse resp, string path)
        {
            var items = Directory.GetFileSystemEntries(path)
                                 .Select(f => Path.GetFileName(f));

            string json = "[" + string.Join(",", items.Select(name => $"\"{name}\"")) + "]";
            byte[] data = Encoding.UTF8.GetBytes(json);

            resp.ContentType = "application/json";
            resp.ContentLength64 = data.Length;
            resp.OutputStream.Write(data, 0, data.Length);
        }

        static void DeleteItem(string path, HttpListenerResponse resp)
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
            else if (File.Exists(path))
                File.Delete(path);
            else
            {
                resp.StatusCode = 404;
                return;
            }
            resp.StatusCode = 204; // No Content
        }

        static void HeadFile(string path, HttpListenerResponse resp)
        {
            if (!File.Exists(path))
            {
                resp.StatusCode = 404;
                return;
            }

            var fi = new FileInfo(path);
            resp.ContentLength64 = fi.Length;
            resp.AddHeader("Last-Modified", fi.LastWriteTimeUtc.ToString("R"));
        }

        static string GetContentType(string path)
        {
            string ext = Path.GetExtension(path).ToLower();
            if (ext == ".txt") return "text/plain";
            if (ext == ".html") return "text/html";
            if (ext == ".jpg" || ext == ".jpeg") return "image/jpeg";
            if (ext == ".png") return "image/png";
            return "application/octet-stream";
        }
    }
}