// <copyright file="ConversionJob_CombinePdf.cs" company="AAllard">License: http://www.gnu.org/licenses/gpl.html GPL version 3.</copyright>

namespace FileConverter.ConversionJobs
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Text;

    using ImageMagick;

    using Debug = FileConverter.Diagnostics.Debug;

    /// <summary>
    /// Combines several images and/or PDF files into a single multi-page PDF.
    /// Images become pages through Magick.NET (same page sizing as "To Pdf"); PDF inputs are merged as they are by
    /// Ghostscript's pdfwrite device, so their text and vector content is kept (never rasterized).
    /// </summary>
    public class ConversionJob_CombinePdf : ConversionJob
    {
        private const float ImageDpi = 200f; // Same as ConversionJob_ImageMagick for image -> PDF.

        private static readonly HashSet<string> JpegExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".jfif" };

        private readonly string[] additionalInputFilePaths;
        private Process ghostscriptProcess;

        public ConversionJob_CombinePdf(ConversionPreset conversionPreset, IReadOnlyList<string> inputFilePaths)
            : base(conversionPreset, SortInputs(inputFilePaths)[0])
        {
            string[] sorted = SortInputs(inputFilePaths);
            this.additionalInputFilePaths = sorted.Skip(1).ToArray();
        }

        public int InputFileCount => this.additionalInputFilePaths.Length + 1;

        public override string InputSummary => this.additionalInputFilePaths.Length == 0
            ? base.InputSummary
            : string.Format(Properties.Resources.CombinedFromFiles, base.InputSummary, this.additionalInputFilePaths.Length);

        /// <summary>
        /// Page order follows the file names as Explorer shows them (natural order: page2 before page10),
        /// not the order in which Explorer hands over the selection.
        /// </summary>
        public static string[] SortInputs(IEnumerable<string> inputFilePaths)
        {
            var paths = inputFilePaths.Where(path => !string.IsNullOrEmpty(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (paths.Count == 0)
            {
                throw new ArgumentException("At least one input file is required.", nameof(inputFilePaths));
            }

            paths.Sort((a, b) =>
            {
                int byName = StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b));
                return byName != 0 ? byName : StrCmpLogicalW(a, b);
            });

            return paths.ToArray();
        }

        protected override void Initialize()
        {
            base.Initialize();

            if (this.ConversionPreset.OutputType != OutputType.Pdf)
            {
                throw new Exception("Combining files is only supported for PDF output.");
            }

            foreach (string path in this.additionalInputFilePaths)
            {
                if (!File.Exists(path))
                {
                    this.ConversionFailed(string.Format(Properties.Resources.ErrorCombineInputMissing, Path.GetFileName(path)));
                    return;
                }

                string category = Helpers.GetExtensionCategory(Path.GetExtension(path).TrimStart('.').ToLowerInvariant());
                if (!IsCombinable(path) || !Helpers.IsOutputTypeCompatibleWithCategory(OutputType.Pdf, category))
                {
                    this.ConversionFailed(string.Format(Properties.Resources.ErrorCombineUnsupportedInput, Path.GetFileName(path)));
                    return;
                }
            }

            if (!IsCombinable(this.InputFilePath))
            {
                this.ConversionFailed(string.Format(Properties.Resources.ErrorCombineUnsupportedInput, Path.GetFileName(this.InputFilePath)));
            }
        }

        protected override int GetOutputFilesCount() => 1;

        protected override void Convert()
        {
            // The base class may have renamed the first input (post conversion action on an output with the same name).
            string[] inputs = new[] { this.InputFilePath }.Concat(this.additionalInputFilePaths).ToArray();
            string tempFolder = Path.Combine(Path.GetTempPath(), "FileConverter-combine-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempFolder);

            try
            {
                MagickNET.SetGhostscriptDirectory(AppContext.BaseDirectory);

                // 1. One PDF per input: images are converted, PDFs are used as they are.
                var parts = new List<string>(inputs.Length);
                for (int index = 0; index < inputs.Length; index++)
                {
                    if (this.CancelIsRequested)
                    {
                        return;
                    }

                    string input = inputs[index];
                    this.UserState = string.Format(Properties.Resources.ConversionStateCombineFile, index + 1, inputs.Length);
                    this.Progress = (float)index / (inputs.Length + 1);

                    if (string.Equals(Path.GetExtension(input), ".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        parts.Add(input);
                        continue;
                    }

                    string part = Path.Combine(tempFolder, $"{index:D5}.pdf");
                    try
                    {
                        ConvertImageToPdf(input, part);
                    }
                    catch (Exception exception)
                    {
                        Debug.Log($"Can't convert '{input}' to PDF: {exception}");
                        this.ConversionFailed(string.Format(Properties.Resources.ErrorCombineFileFailed, Path.GetFileName(input), exception.Message));
                        return;
                    }

                    parts.Add(part);
                }

                // 2. Merge with Ghostscript into a plain-named temp file ('%' in -sOutputFile is a format specifier), then move it in place.
                this.UserState = Properties.Resources.ConversionStateCombinePages;
                this.Progress = (float)inputs.Length / (inputs.Length + 1);

                string merged = Path.Combine(tempFolder, "combined.pdf");
                if (!this.RunGhostscript(parts, merged, tempFolder))
                {
                    return;
                }

                if (File.Exists(this.OutputFilePath))
                {
                    File.Delete(this.OutputFilePath);
                }

                File.Move(merged, this.OutputFilePath);
            }
            finally
            {
                try
                {
                    Directory.Delete(tempFolder, true);
                }
                catch (Exception exception)
                {
                    Debug.Log($"Can't delete temporary folder '{tempFolder}': {exception.Message}");
                }
            }
        }

        public override void Cancel()
        {
            base.Cancel();

            try
            {
                Process process = this.ghostscriptProcess;
                if (process != null && !process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (Exception exception)
            {
                Debug.Log($"Can't stop Ghostscript: {exception.Message}");
            }
        }

        protected override void OnConversionSucceed()
        {
            // The base class applies the post conversion action (move to archive / delete) to the first input; do the same for the others.
            foreach (string path in this.additionalInputFilePaths)
            {
                try
                {
                    switch (this.ConversionPreset.InputPostConversionAction)
                    {
                        case InputPostConversionAction.MoveInArchiveFolder:
                            string archivePath = Path.Combine(Path.GetDirectoryName(path), this.ConversionPreset.ConversionArchiveFolderName);
                            Directory.CreateDirectory(archivePath);
                            string newPath = PathHelpers.GenerateUniquePath(Path.Combine(archivePath, Path.GetFileName(path)));
                            File.Move(path, newPath);
                            Debug.Log($"Input file moved in archive folder: '{newPath}'");
                            break;

                        case InputPostConversionAction.Delete:
                            File.Delete(path);
                            Debug.Log($"Input file deleted: '{path}'");
                            break;
                    }
                }
                catch (Exception exception)
                {
                    Debug.Log($"Post conversion action failed for '{path}': {exception.Message}");
                }
            }

            base.OnConversionSucceed();
        }

        private static bool IsCombinable(string path)
        {
            string extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            return extension == "pdf" || Helpers.GetExtensionCategory(extension) == Helpers.InputCategoryNames.Image;
        }

        private static void ConvertImageToPdf(string input, string output)
        {
            bool isTiff = Path.GetExtension(input).StartsWith(".tif", StringComparison.OrdinalIgnoreCase);
            bool isJpeg = JpegExtensions.Contains(Path.GetExtension(input));

            using (var images = new MagickImageCollection())
            {
                if (isTiff)
                {
                    images.Read(input); // Every page of a multipage TIFF.
                }
                else
                {
                    images.Add(new MagickImage(input)); // First frame only.
                }

                foreach (IMagickImage<ushort> image in images)
                {
                    image.AutoOrient(); // Phone photos: honor the EXIF orientation.

                    if (image.HasAlpha)
                    {
                        image.BackgroundColor = MagickColors.White;
                        image.Alpha(AlphaAction.Remove);
                    }

                    image.Density = new Density(ImageDpi);

                    // Photos stay JPEG (small), everything else is stored losslessly.
                    image.Settings.Compression = isJpeg ? CompressionMethod.JPEG : CompressionMethod.Zip;
                    if (isJpeg)
                    {
                        image.Quality = 95;
                    }
                }

                images.Write(output, MagickFormat.Pdf);
            }
        }

        private bool RunGhostscript(IReadOnlyList<string> parts, string output, string tempFolder)
        {
            string ghostscriptPath = Path.Combine(AppContext.BaseDirectory, "gswin64c.exe");

            var arguments = new List<string>
            {
                "-q", "-dNOPAUSE", "-dBATCH", "-dSAFER",
                "-sDEVICE=pdfwrite",
                "-dAutoRotatePages=/None",

                // Keep image quality: no downsampling, JPEG streams passed through, other images stored losslessly.
                "-dDownsampleColorImages=false", "-dDownsampleGrayImages=false", "-dDownsampleMonoImages=false",
                "-dPassThroughJPEGImages=true",
                "-dAutoFilterColorImages=false", "-sColorImageFilter=FlateEncode",
                "-dAutoFilterGrayImages=false", "-sGrayImageFilter=FlateEncode",

                "-sOutputFile=" + output,
            };

            var startInfo = new ProcessStartInfo(ghostscriptPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                WorkingDirectory = tempFolder,
            };

            // Long selections: pass the inputs through an argument file instead of the (32K) command line.
            int length = arguments.Sum(argument => argument.Length + 3) + parts.Sum(part => part.Length + 3);
            if (length > 30000)
            {
                string argumentFile = Path.Combine(tempFolder, "inputs.txt");
                File.WriteAllLines(argumentFile, parts.Select(part => "\"" + part.Replace("\\", "/") + "\""), new UTF8Encoding(false));
                arguments.Add("@" + argumentFile);
            }
            else
            {
                arguments.AddRange(parts);
            }

            foreach (string argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            Debug.Log($"Execute command: {ghostscriptPath} {string.Join(" ", arguments.Select(argument => "\"" + argument + "\""))}");

            var errors = new StringBuilder();
            using (Process process = Process.Start(startInfo))
            {
                this.ghostscriptProcess = process;
                ChildProcessJob.Add(process);

                process.OutputDataReceived += (sender, args) => { if (args.Data != null) { Debug.Log(args.Data); } };
                process.ErrorDataReceived += (sender, args) => { if (args.Data != null) { errors.AppendLine(args.Data); } };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                while (!process.WaitForExit(200))
                {
                    if (this.CancelIsRequested)
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch (InvalidOperationException)
                        {
                        }
                    }
                }

                process.WaitForExit();
                this.ghostscriptProcess = null;

                if (this.CancelIsRequested)
                {
                    return false;
                }

                if (process.ExitCode != 0 || !File.Exists(output))
                {
                    string message = errors.ToString().Trim();
                    Debug.Log($"Ghostscript failed ({process.ExitCode}): {message}");
                    this.ConversionFailed(string.Format(Properties.Resources.ErrorCombineMergeFailed, FirstLine(message)));
                    return false;
                }
            }

            return true;
        }

        private static string FirstLine(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            int end = text.IndexOfAny(new[] { '\r', '\n' });
            return end < 0 ? text : text.Substring(0, end);
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int StrCmpLogicalW(string x, string y);
    }
}
