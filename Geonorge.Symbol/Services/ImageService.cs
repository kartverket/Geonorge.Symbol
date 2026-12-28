using ImageMagick;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Configuration;
using System.Globalization;
using System.Threading;
using Geonorge.Symbol.Models;
using System.Text.RegularExpressions;
using System.Diagnostics;

namespace Geonorge.Symbol.Services
{
    public class ImageService
    {
        // Files are stored under ~/files which is served by IIS, so only known
        // symbol/image formats may be written there (never server-executable types).
        public static readonly HashSet<string> AllowedSymbolFileExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".svg", ".png", ".jpg", ".jpeg", ".gif", ".tif", ".tiff",
            ".pdf", ".ai", ".eps", ".emf", ".wmf",
            ".sld", ".qml", ".style", ".lyr", ".lyrx"
        };

        public static readonly HashSet<string> AllowedThumbnailExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".svg", ".png", ".jpg", ".jpeg", ".gif"
        };

        /// <summary>
        /// Returns the lower-cased extension of fileName, or throws FileException if it is not allowed.
        /// </summary>
        public static string GetValidatedExtension(string fileName, ISet<string> allowedExtensions)
        {
            var ext = Path.GetExtension(fileName ?? "");
            if (string.IsNullOrEmpty(ext) || !allowedExtensions.Contains(ext))
                throw new FileException("Filtypen er ikke tillatt. Tillatte filtyper: " + string.Join(", ", allowedExtensions));

            return ext.ToLowerInvariant();
        }

        public static void ValidateUploads(IEnumerable<HttpPostedFileBase> files, ISet<string> allowedExtensions)
        {
            if (files == null)
                return;

            foreach (var file in files.Where(f => f != null))
                GetValidatedExtension(file.FileName, allowedExtensions);
        }

        public string ConvertImage(HttpPostedFileBase file, Models.Symbol symbol, string format, Models.SymbolFile symbolFile, int maxWidth = 0, bool useWidthInFilname = true)
        {
            string targetFolder = System.Web.HttpContext.Current.Server.MapPath("~/files");
            if (!string.IsNullOrEmpty(symbol.SymbolPackages.FirstOrDefault()?.Folder))
                targetFolder = targetFolder + "\\" + symbol.SymbolPackages.FirstOrDefault().Folder;

            var ext = "." + format;

            string fileName;

            MagickReadSettings readerSettings = new MagickReadSettings();
            readerSettings.Height = 1500;
            readerSettings.Width = 1500;
            readerSettings.BackgroundColor = MagickColors.Transparent;
            if (file.ContentType.Equals("image/svg+xml"))
            {
                readerSettings.Format = MagickFormat.Svg;
            }

            using (MemoryStream memStream = new MemoryStream())
            {
                file.InputStream.CopyTo(memStream);

                memStream.Position = 0;

                using (MagickImage image = new MagickImage(memStream, readerSettings))
                {
                    switch (format)
                    {
                        case "png":
                            {
                                image.Format = MagickFormat.Png32;
                                break;
                            }
                        case "jpg":
                            {
                                image.Format = MagickFormat.Jpg;
                                break;
                            }
                        case "gif":
                            {
                                image.Format = MagickFormat.Gif;
                                image.Settings.ColorType = ColorType.TrueColorAlpha;
                                break;
                            }
                        case "ai":
                            {
                                image.Format = MagickFormat.Ai;
                                break;
                            }
                        case "svg":
                            {
                                image.Format = MagickFormat.Svg;
                                break;
                            }
                        case "tiff":
                            {
                                image.Format = MagickFormat.Tif;
                                image.Settings.Compression = CompressionMethod.Zip;
                                break;
                            }
                        default:
                            {
                                image.Format = MagickFormat.Png;
                                break;
                            }
                    }

                    if(maxWidth > 0)
                        image.Resize(new MagickGeometry { IgnoreAspectRatio = false, Width = (uint)maxWidth, Height=0 });

                    fileName = CreateFileName(symbol, ext, targetFolder, symbolFile, image.Width.ToString(), useWidthInFilname);
                    string targetPath = Path.Combine(targetFolder, fileName);
                    image.Write(targetPath);

                }
            }

            return fileName;
        }

        public string ConvertToGif(string inputFileName, Models.Symbol symbol, string format, Models.SymbolFile symbolFile, int maxWidth = 0, bool useWidthInFilname = true)
        {
            string targetFolder = System.Web.HttpContext.Current.Server.MapPath("~/files");
            if (!string.IsNullOrEmpty(symbol.SymbolPackages.FirstOrDefault()?.Folder))
                targetFolder = targetFolder + "\\" + symbol.SymbolPackages.FirstOrDefault().Folder;

            var ext = "." + format;

            string fileName;

            MagickReadSettings readerSettings = new MagickReadSettings();
            readerSettings.Height = 1500;
            readerSettings.Width = 1500;
            readerSettings.BackgroundColor = MagickColors.Transparent;

            using (MemoryStream memStream = new MemoryStream())
            {
                using (MagickImage image = new MagickImage(targetFolder + "\\" + inputFileName, readerSettings))
                {     
                    image.Format = MagickFormat.Gif;
                    image.Settings.ColorType = ColorType.TrueColorAlpha;

                    if (maxWidth > 0)
                        image.Resize(new MagickGeometry { IgnoreAspectRatio = false, Width = (uint)maxWidth, Height = 0 });

                    fileName = CreateFileName(symbol, ext, targetFolder, symbolFile, image.Width.ToString(), useWidthInFilname);
                    string targetPath = Path.Combine(targetFolder, fileName);
                    image.Write(targetPath);
                }

            }

            return fileName;
        }

        public string SaveImage(HttpPostedFileBase file, Models.Symbol symbol, Models.SymbolFile symbolFile, int width = 0, bool useWidthInFilname = false)
        {

            string targetFolder = System.Web.HttpContext.Current.Server.MapPath("~/files");
            if (!string.IsNullOrEmpty(symbol.SymbolPackages.FirstOrDefault()?.Folder))
                targetFolder = targetFolder + "\\" + symbol.SymbolPackages.FirstOrDefault().Folder;

            var ext = GetValidatedExtension(file.FileName, AllowedSymbolFileExtensions);

            string fileName = CreateFileName(symbol, ext, targetFolder, symbolFile, width.ToString(), useWidthInFilname);

            string targetPath = Path.Combine(targetFolder, fileName);
            file.SaveAs(targetPath);

            return fileName;

        }

        public string SaveThumbnail(HttpPostedFileBase file, Models.Symbol symbol)
        {

            string targetFolder = System.Web.HttpContext.Current.Server.MapPath("~/files/thumbnail");

            var ext = GetValidatedExtension(file.FileName, AllowedThumbnailExtensions);
            string format = ext.Replace(".", "");

            string fileName = CreateFileName(symbol, ext, targetFolder);

            if(format == "svg")
            {
                string targetPath = Path.Combine(targetFolder, fileName);
                file.SaveAs(targetPath);
            }
            else
            { 
            MagickReadSettings readerSettings = new MagickReadSettings();
            readerSettings.Height = 1500;
            readerSettings.Width = 1500;
            readerSettings.BackgroundColor = MagickColors.Transparent;
            if (file.ContentType.Equals("image/svg+xml"))
            {
                readerSettings.Format = MagickFormat.Svg;
            }

                using (MemoryStream memStream = new MemoryStream())
                {
                    file.InputStream.CopyTo(memStream);

                    using (MagickImage image = new MagickImage(memStream, readerSettings))
                    {
                        switch (format)
                        {
                            case "png":
                                {
                                    image.Format = MagickFormat.Png32;
                                    break;
                                }
                            case "jpg":
                                {
                                    image.Format = MagickFormat.Jpg;
                                    break;
                                }
                            case "gif":
                                {
                                    image.Format = MagickFormat.Gif;
                                    image.Settings.ColorType = ColorType.TrueColorAlpha;
                                    break;
                                }
                            case "svg":
                                {
                                    image.Format = MagickFormat.Svg;
                                    break;
                                }
                            default:
                                {
                                    image.Format = MagickFormat.Png;
                                    break;
                                }
                        }

                        image.Resize(new MagickGeometry { IgnoreAspectRatio = false, Width = 50, Height = 0 });

                        string targetPath = Path.Combine(targetFolder, fileName);
                        image.Write(targetPath);

                    }
                }
            }

            return fileName;

        }

        public string CreateFileName(Models.Symbol symbol, string ext, string targetFolder = null, Models.SymbolFile symbolFile = null, string width = null, bool useWidthInFilname = true)
        {
            if(string.IsNullOrEmpty(targetFolder))
                targetFolder = System.Web.HttpContext.Current.Server.MapPath("~/files");
 
            string filename;

            filename = MakeSeoFriendlyString(symbol.Name);
            if (symbolFile != null)
            {
                if (!string.IsNullOrEmpty(symbolFile.Type))
                    filename = filename + "_" + MakeSeoFriendlyString(symbolFile.Type);

                if (!string.IsNullOrEmpty(symbolFile.Color))
                    filename = filename + "_" + MakeSeoFriendlyString(symbolFile.Color);

                if (useWidthInFilname && !string.IsNullOrEmpty(width) && width != "0" && ext != ".pdf" && ext != ".ai")
                    filename = filename + "_" + MakeSeoFriendlyString(width);

            }

            string additionalNumber = "";
            

            for (int i = 1; ; i++)
            {
                if(!File.Exists(Path.Combine(targetFolder, filename + additionalNumber + ext)))
                {
                    filename = filename + additionalNumber + ext;
                    break;
                }

                additionalNumber = i.ToString();
            }

            return filename;
        }

        public int GetWidth(HttpPostedFileBase uploadFile)
        {
            int width = 0;
            try {
                using (MemoryStream memStream = new MemoryStream())
                {
                    uploadFile.InputStream.CopyTo(memStream);

                    using (MagickImage image = new MagickImage(memStream))
                    {
                        width = (int)image.Width;
                    }
                }
            }
            catch (Exception ex) { }

            return width;
        }

        public static string MakeSeoFriendlyString(string input)
        {
            string encodedUrl = (input ?? "").ToLower();

            // trim leading & trailing characters
            encodedUrl = encodedUrl.Trim(' ');

            // replace space with minus
            encodedUrl = Regex.Replace(encodedUrl, " ", "-");

            // replace & with and
            encodedUrl = Regex.Replace(encodedUrl, @"\&+", "and");

            // remove characters
            encodedUrl = encodedUrl.Replace("'", "");

            // replace norwegian characters
            encodedUrl = encodedUrl.Replace("å", "aa").Replace("æ", "ae").Replace("ø", "oe");

            // remove invalid characters
            encodedUrl = Regex.Replace(encodedUrl, @"[^a-z0-9_-]", "");


            return encodedUrl;
        }

    }
}