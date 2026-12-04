using System.IO;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A file's media type from its extension: the MIME type sent with an upload, and whether it is a picture or a video.
    /// </summary>
    internal static class MediaTypes
    {
        public static string MimeOf(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".mov": return ("video/quicktime");
                case ".mp4": case ".m4v": return ("video/mp4");
                case ".webm": return ("video/webm");
                case ".gif": return ("image/gif");
                case ".webp": return ("image/webp");
                case ".png": return ("image/png");
                case ".jpg": case ".jpeg": return ("image/jpeg");
                case ".pdf": return ("application/pdf");
                case ".zip": return ("application/zip");
                case ".json": return ("application/json");
                case ".txt": case ".log": case ".md": case ".cs": case ".uss": case ".uxml": case ".shader": return ("text/plain");
                default: return ("application/octet-stream");
            }
        }

        /// <summary>.mp4, .mov, .webm or .m4v</summary>
        public static bool IsVideo(string path)
        {
            return (MimeOf(path).StartsWith("video/"));
        }

        /// <summary>.png, .jpg, .jpeg, .gif or .webp</summary>
        public static bool IsPicture(string path)
        {
            return (MimeOf(path).StartsWith("image/"));
        }
    }
}
