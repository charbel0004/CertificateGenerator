using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using ClosedXML.Excel;
using PdfSharpCore.Drawing;
using PdfSharpCore.Fonts;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.IO;

var exitCode = await ProgramEntry.RunAsync(args);
return exitCode;

static class ProgramEntry
{
    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            var options = args.Length == 0
                ? await CommandLineOptions.PromptWithNativeDialogsAsync()
                : CommandLineOptions.Parse(args);

            options.Validate();

            CertificateFontResolver.Register(options.FontDirectoryPath);

            var participantNames = ExcelNameReader.ReadNames(options.ExcelPath);
            CertificatePdfGenerator.Generate(options, participantNames);

            var successMessage =
                $"Generated {participantNames.Count} certificate(s) at '{Path.GetFullPath(options.OutputPath)}'.";

            Console.WriteLine(successMessage);

            if (options.ShowDialogs)
            {
                await MacDialogService.ShowInfoAsync(successMessage);
            }

            return 0;
        }
        catch (OperationCanceledException)
        {
            return 1;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Error: {exception.Message}");
            return 1;
        }
    }
}

sealed record CommandLineOptions(
    string ExcelPath,
    string ProgramName,
    DateTime CertificateDate,
    string OutputPath,
    int TemplatePage,
    string TemplatePdfPath,
    string FontDirectoryPath,
    bool ShowDialogs)
{
    public static CommandLineOptions Parse(string[] args)
    {
        string? excelPath = null;
        string? programName = null;
        DateTime? certificateDate = null;
        string? outputPath = null;
        string? templatePdfPath = null;
        var templatePage = 1;

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];

            switch (argument)
            {
                case "--excel":
                    excelPath = ReadValue(args, ref index, argument);
                    break;
                case "--program":
                    programName = ReadValue(args, ref index, argument);
                    break;
                case "--date":
                    var rawDate = ReadValue(args, ref index, argument);
                    if (!DateTime.TryParseExact(
                            rawDate,
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out var parsedDate))
                    {
                        throw new ArgumentException("`--date` must use the YYYY-MM-DD format.");
                    }

                    certificateDate = parsedDate;
                    break;
                case "--output":
                    outputPath = ReadValue(args, ref index, argument);
                    break;
                case "--template":
                    templatePdfPath = ReadValue(args, ref index, argument);
                    break;
                case "--template-page":
                    var rawTemplatePage = ReadValue(args, ref index, argument);
                    if (!int.TryParse(rawTemplatePage, out templatePage) || templatePage <= 0)
                    {
                        throw new ArgumentException("`--template-page` must be a positive integer.");
                    }

                    break;
                case "--help":
                case "-h":
                    throw new ArgumentException(UsageText);
                default:
                    throw new ArgumentException($"Unknown argument `{argument}`.{Environment.NewLine}{UsageText}");
            }
        }

        if (string.IsNullOrWhiteSpace(excelPath) ||
            string.IsNullOrWhiteSpace(programName) ||
            string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException(UsageText);
        }

        return Create(
            excelPath,
            programName,
            certificateDate ?? DateTime.Today,
            outputPath,
            templatePdfPath,
            templatePage,
            showDialogs: false);
    }

    public static async Task<CommandLineOptions> PromptWithNativeDialogsAsync()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            throw new ArgumentException(UsageText);
        }

        var excelPath = await MacDialogService.ChooseExcelFileAsync();
        var programName = await MacDialogService.PromptForProgramNameAsync();
        var certificateDate = await MacDialogService.ChooseCertificateDateAsync();
        var suggestedName = BuildSuggestedOutputFileName(excelPath, programName);
        var outputPath = await MacDialogService.ChooseOutputPdfAsync(suggestedName);

        return Create(excelPath, programName, certificateDate, outputPath, templatePdfPath: null, templatePage: 1, showDialogs: true);
    }

    public void Validate()
    {
        if (!File.Exists(ExcelPath))
        {
            throw new FileNotFoundException($"Excel file not found: {ExcelPath}");
        }

        if (!File.Exists(TemplatePdfPath))
        {
            throw new FileNotFoundException($"Template PDF not found: {TemplatePdfPath}");
        }

        if (string.IsNullOrWhiteSpace(ProgramName))
        {
            throw new ArgumentException("`--program` cannot be empty.");
        }

        if (!Directory.Exists(FontDirectoryPath))
        {
            throw new DirectoryNotFoundException($"Font directory not found: {FontDirectoryPath}");
        }
    }

    private static CommandLineOptions Create(
        string excelPath,
        string programName,
        DateTime certificateDate,
        string outputPath,
        string? templatePdfPath,
        int templatePage,
        bool showDialogs)
    {
        return new CommandLineOptions(
            Path.GetFullPath(excelPath),
            programName.Trim(),
            certificateDate.Date,
            Path.GetFullPath(outputPath),
            templatePage,
            Path.GetFullPath(string.IsNullOrWhiteSpace(templatePdfPath)
                ? CertificateLayout.GetDefaultTemplatePdfPath()
                : templatePdfPath),
            Path.Combine(AppContext.BaseDirectory, "Fonts"),
            showDialogs);
    }

    private static string BuildSuggestedOutputFileName(string excelPath, string programName)
    {
        var excelFileName = Path.GetFileNameWithoutExtension(excelPath);
        var sanitizedProgramName = string.Concat(programName.Select(character =>
            Path.GetInvalidFileNameChars().Contains(character) ? '-' : character));

        return $"{excelFileName} - {sanitizedProgramName}.pdf";
    }

    private static string ReadValue(string[] args, ref int index, string optionName)
    {
        var valueIndex = index + 1;
        if (valueIndex >= args.Length || args[valueIndex].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Missing value for `{optionName}`.");
        }

        index = valueIndex;
        return args[valueIndex];
    }

    private const string UsageText =
        """
        Usage:
          dotnet run -- --excel "/path/people.xlsx" --program "Youth & Health Training" --date "2026-04-20" --output "/path/certificates.pdf" [--template "/path/template.pdf"] [--template-page 1]

        If no arguments are provided on macOS, the app opens native dialogs for Excel selection, program name, certificate date, and save location.
        """;
}

static class ExcelNameReader
{
    public static IReadOnlyList<string> ReadNames(string excelPath)
    {
        using var workbook = new XLWorkbook(excelPath);
        var worksheet = workbook.Worksheet(1);
        var firstUsedRow = worksheet.FirstRowUsed()
            ?? throw new InvalidOperationException("The first worksheet is empty.");

        var names = TryReadFromNamedSingleColumn(worksheet, firstUsedRow.RowNumber())
            ?? TryReadFromNamedTwoColumns(worksheet, firstUsedRow.RowNumber())
            ?? TryReadFromFlexibleColumns(worksheet)
            ?? throw new InvalidOperationException(
                "The first worksheet must contain either a `Name` column, two name columns, or one/two populated columns with participant names.");

        if (names.Count == 0)
        {
            throw new InvalidOperationException("The Excel file contains no valid participant names.");
        }

        return names;
    }

    private static List<string>? TryReadFromNamedSingleColumn(IXLWorksheet worksheet, int firstUsedRowNumber)
    {
        var headerRow = worksheet.Row(firstUsedRowNumber);
        var nameColumn = headerRow.CellsUsed()
            .FirstOrDefault(cell => NormalizeHeader(cell.GetString()) == "name")
            ?.Address.ColumnNumber;

        if (nameColumn is null)
        {
            return null;
        }

        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? firstUsedRowNumber;
        var names = new List<string>();

        for (var rowNumber = firstUsedRowNumber + 1; rowNumber <= lastRow; rowNumber++)
        {
            var rawName = worksheet.Row(rowNumber).Cell(nameColumn.Value).GetString().Trim();
            if (!string.IsNullOrWhiteSpace(rawName))
            {
                names.Add(rawName);
            }
        }

        return names;
    }

    private static List<string>? TryReadFromNamedTwoColumns(IXLWorksheet worksheet, int firstUsedRowNumber)
    {
        var headerRow = worksheet.Row(firstUsedRowNumber);
        var namedCells = headerRow.CellsUsed().ToList();

        var firstNameColumn = namedCells
            .FirstOrDefault(cell => IsFirstNameHeader(cell.GetString()))
            ?.Address.ColumnNumber;

        var lastNameColumn = namedCells
            .FirstOrDefault(cell => IsLastNameHeader(cell.GetString()))
            ?.Address.ColumnNumber;

        if (firstNameColumn is null || lastNameColumn is null)
        {
            return null;
        }

        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? firstUsedRowNumber;
        var names = new List<string>();

        for (var rowNumber = firstUsedRowNumber + 1; rowNumber <= lastRow; rowNumber++)
        {
            var firstName = worksheet.Row(rowNumber).Cell(firstNameColumn.Value).GetString().Trim();
            var lastName = worksheet.Row(rowNumber).Cell(lastNameColumn.Value).GetString().Trim();
            var fullName = CombineNameParts(firstName, lastName);

            if (!string.IsNullOrWhiteSpace(fullName))
            {
                names.Add(fullName);
            }
        }

        return names;
    }

    private static List<string>? TryReadFromFlexibleColumns(IXLWorksheet worksheet)
    {
        var usedRange = worksheet.RangeUsed();
        if (usedRange is null)
        {
            return null;
        }

        var candidateColumns = Enumerable.Range(1, usedRange.ColumnCount())
            .Select(index => new CandidateColumn(
                index,
                usedRange.Rows()
                    .Select(row => row.Cell(index).GetString().Trim())
                    .ToList()))
            .Where(column => column.Values.Any(value => !string.IsNullOrWhiteSpace(value)))
            .ToList();

        if (candidateColumns.Count is < 1 or > 2)
        {
            return null;
        }

        var rowCount = candidateColumns.Max(column => column.Values.Count);
        var names = new List<string>();

        for (var rowIndex = 0; rowIndex < rowCount; rowIndex++)
        {
            var parts = candidateColumns
                .Select(column => rowIndex < column.Values.Count ? column.Values[rowIndex] : string.Empty)
                .Select(value => value.Trim())
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();

            if (parts.Count == 0)
            {
                continue;
            }

            var combinedValue = string.Join(" ", parts);
            if (LooksLikeSheetTitle(combinedValue))
            {
                continue;
            }

            names.Add(combinedValue);
        }

        return names;
    }

    private static string CombineNameParts(string firstName, string lastName)
    {
        return string.Join(" ", new[] { firstName, lastName }.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    private static bool IsFirstNameHeader(string value)
    {
        var normalized = NormalizeHeader(value);
        return normalized is "firstname" or "first" or "givenname";
    }

    private static bool IsLastNameHeader(string value)
    {
        var normalized = NormalizeHeader(value);
        return normalized is "lastname" or "last" or "familyname" or "surname";
    }

    private static string NormalizeHeader(string value)
    {
        return new string(value
            .Trim()
            .Where(character => char.IsLetterOrDigit(character))
            .Select(char.ToLowerInvariant)
            .ToArray());
    }

    private static bool LooksLikeSheetTitle(string value)
    {
        return value.EndsWith(':') ||
               value.Contains("certificate names", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record CandidateColumn(int ColumnIndex, List<string> Values);
}

static class CertificatePdfGenerator
{
    public static void Generate(CommandLineOptions options, IReadOnlyList<string> participantNames)
    {
        using var templateDocument = PdfReader.Open(options.TemplatePdfPath, PdfDocumentOpenMode.Import);
        if (options.TemplatePage > templateDocument.PageCount)
        {
            throw new InvalidOperationException(
                $"Template page {options.TemplatePage} does not exist. The template PDF has {templateDocument.PageCount} page(s).");
        }

        var templatePage = templateDocument.Pages[options.TemplatePage - 1];
        using var templateForm = XPdfForm.FromFile(options.TemplatePdfPath);
        templateForm.PageNumber = options.TemplatePage;

        using var outputDocument = new PdfDocument();

        foreach (var participantName in participantNames)
        {
            var outputPage = outputDocument.AddPage();
            outputPage.Width = templatePage.Width;
            outputPage.Height = templatePage.Height;

            using var graphics = XGraphics.FromPdfPage(outputPage);
            graphics.DrawImage(templateForm, 0, 0, outputPage.Width.Point, outputPage.Height.Point);

            DrawParticipantName(graphics, participantName);
            DrawProgramLine(graphics, options.ProgramName);
            DrawCertificateDate(graphics, options.CertificateDate);
        }

        var outputDirectory = Path.GetDirectoryName(options.OutputPath);
        if (!string.IsNullOrWhiteSpace(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        outputDocument.Save(options.OutputPath);
    }

    private static void DrawParticipantName(XGraphics graphics, string participantName)
    {
        graphics.DrawRectangle(XBrushes.White, CertificateLayout.NameBlankRect);

        var font = CreateFittedFont(
            graphics,
            participantName,
            CertificateLayout.NameFontFamily,
            XFontStyle.Regular,
            CertificateLayout.NameFontSize,
            CertificateLayout.MinNameFontSize,
            CertificateLayout.NameTextRect.Width);

        graphics.DrawString(
            participantName,
            font,
            XBrushes.Black,
            CertificateLayout.NameTextRect,
            XStringFormats.Center);
    }

    private static void DrawProgramLine(XGraphics graphics, string programName)
    {
        graphics.DrawRectangle(XBrushes.White, CertificateLayout.ProgramBlankRect);

        const string suffix = "LRCY";
        var prefix = $"6 hours of {programName} by the ";

        var font = CreateFittedFont(
            graphics,
            prefix + suffix,
            CertificateLayout.ProgramFontFamily,
            XFontStyle.Bold,
            CertificateLayout.ProgramFontSize,
            CertificateLayout.MinProgramFontSize,
            CertificateLayout.ProgramTextRect.Width);

        var prefixWidth = graphics.MeasureString(prefix, font).Width;
        var suffixWidth = graphics.MeasureString(suffix, font).Width;
        var totalWidth = prefixWidth + suffixWidth;
        var startX = CertificateLayout.ProgramTextRect.Left +
            Math.Max(0, (CertificateLayout.ProgramTextRect.Width - totalWidth) / 2d);

        var prefixRect = new XRect(
            startX,
            CertificateLayout.ProgramTextRect.Top,
            prefixWidth,
            CertificateLayout.ProgramTextRect.Height);

        var suffixRect = new XRect(
            startX + prefixWidth,
            CertificateLayout.ProgramTextRect.Top,
            suffixWidth,
            CertificateLayout.ProgramTextRect.Height);

        graphics.DrawString(prefix, font, XBrushes.Black, prefixRect, XStringFormats.CenterLeft);
        graphics.DrawString(
            suffix,
            font,
            new XSolidBrush(CertificateLayout.LrcyRed),
            suffixRect,
            XStringFormats.CenterLeft);
    }

    private static void DrawCertificateDate(XGraphics graphics, DateTime certificateDate)
    {
        graphics.DrawRectangle(XBrushes.White, CertificateLayout.DateBlankRect);

        var linePen = new XPen(XColors.Black, 0.8d);
        graphics.DrawLine(
            linePen,
            CertificateLayout.DateLineStart.X,
            CertificateLayout.DateLineStart.Y,
            CertificateLayout.DateLineEnd.X,
            CertificateLayout.DateLineEnd.Y);

        var font = new XFont(
            CertificateLayout.FooterFontFamily,
            CertificateLayout.DateFontSize,
            XFontStyle.Regular);

        graphics.DrawString(
            certificateDate.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture),
            font,
            XBrushes.Black,
            CertificateLayout.DateTextRect,
            XStringFormats.Center);
    }

    private static XFont CreateFittedFont(
        XGraphics graphics,
        string text,
        string fontFamily,
        XFontStyle fontStyle,
        double maxFontSize,
        double minFontSize,
        double availableWidth)
    {
        for (var fontSize = maxFontSize; fontSize >= minFontSize; fontSize -= 0.5d)
        {
            var font = new XFont(fontFamily, fontSize, fontStyle);
            if (graphics.MeasureString(text, font).Width <= availableWidth)
            {
                return font;
            }
        }

        return new XFont(fontFamily, minFontSize, fontStyle);
    }
}

static class CertificateLayout
{
    public const string NameFontFamily = "Quattrocento";
    public const string ProgramFontFamily = "Open Sans";
    public const string FooterFontFamily = "Open Sans";
    public const double NameFontSize = 53.33d;
    public const double MinNameFontSize = 26d;
    public const double ProgramFontSize = 26.66d;
    public const double MinProgramFontSize = 12d;
    public const double DateFontSize = 16d;

    public static readonly XRect NameBlankRect = new(155d, 295d, 535d, 58d);
    public static readonly XRect NameTextRect = new(155d, 288d, 535d, 58d);
    public static readonly XRect ProgramBlankRect = new(172d, 388d, 494d, 42d);
    public static readonly XRect ProgramTextRect = new(172d, 386d, 494d, 34d);
    public static readonly XRect DateBlankRect = new(540d, 482d, 172d, 30d);
    public static readonly XRect DateTextRect = new(584d, 479d, 110d, 18d);
    public static readonly XPoint DateLineStart = new(545d, 506d);
    public static readonly XPoint DateLineEnd = new(709d, 506d);
    public static readonly XColor LrcyRed = XColor.FromArgb(238, 34, 34);

    public static string GetDefaultTemplatePdfPath()
    {
        return Path.Combine(AppContext.BaseDirectory, "Template", "certificate-template.pdf");
    }
}

static class MacDialogService
{
    public static async Task<string> ChooseExcelFileAsync()
    {
        return await RunAppleScriptAsync(
            """
            POSIX path of (choose file with prompt "Select the Excel file" of type {"org.openxmlformats.spreadsheetml.sheet", "com.microsoft.excel.xls"})
            """);
    }

    public static async Task<string> ChooseOutputPdfAsync(string suggestedFileName)
    {
        var escapedName = EscapeAppleScriptString(suggestedFileName);
        return await RunAppleScriptAsync(
            $"""
            POSIX path of (choose file name with prompt "Choose where to save the PDF" default name "{escapedName}")
            """);
    }

    public static async Task<string> PromptForProgramNameAsync()
    {
        var result = await RunAppleScriptAsync(
            """
            text returned of (display dialog "Enter the program name for all certificates:" default answer "")
            """);

        if (string.IsNullOrWhiteSpace(result))
        {
            throw new ArgumentException("Program name cannot be empty.");
        }

        return result.Trim();
    }

    public static async Task<DateTime> ChooseCertificateDateAsync()
    {
        var result = await RunJavaScriptAsync(
            """
            ObjC.import('Cocoa');

            function run() {
                const application = $.NSApplication.sharedApplication;
                application.activateIgnoringOtherApps(true);

                const picker = $.NSDatePicker.alloc.initWithFrame($.NSMakeRect(0, 0, 300, 160));
                picker.setDatePickerStyle(1);
                picker.setDatePickerElements(224);
                picker.setDateValue($.NSDate.date);

                const alert = $.NSAlert.alloc.init;
                alert.messageText = 'Choose the certificate date';
                alert.informativeText = 'This date will appear on every generated certificate.';
                alert.addButtonWithTitle('Choose');
                alert.addButtonWithTitle('Cancel');
                alert.accessoryView = picker;

                const response = Number(alert.runModal);
                if (response !== 1000) {
                    throw new Error('User canceled');
                }

                const formatter = $.NSDateFormatter.alloc.init;
                formatter.locale = $.NSLocale.localeWithLocaleIdentifier('en_US_POSIX');
                formatter.dateFormat = 'yyyy-MM-dd';
                return ObjC.unwrap(formatter.stringFromDate(picker.dateValue));
            }
            """);

        if (!DateTime.TryParseExact(
                result,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var selectedDate))
        {
            throw new InvalidOperationException("The selected certificate date could not be read.");
        }

        return selectedDate;
    }

    public static Task ShowInfoAsync(string message)
    {
        var escapedMessage = EscapeAppleScriptString(message);
        return RunAppleScriptAsync($"display dialog \"{escapedMessage}\" buttons {{\"OK\"}} default button \"OK\"");
    }

    private static async Task<string> RunAppleScriptAsync(string script)
    {
        return await RunOsaScriptAsync(script, language: null);
    }

    private static async Task<string> RunJavaScriptAsync(string script)
    {
        return await RunOsaScriptAsync(script, "JavaScript");
    }

    private static async Task<string> RunOsaScriptAsync(string script, string? language)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "osascript",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        if (language is not null)
        {
            startInfo.ArgumentList.Add("-l");
            startInfo.ArgumentList.Add(language);
        }

        startInfo.ArgumentList.Add("-e");
        startInfo.ArgumentList.Add(script);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start osascript.");

        var output = await process.StandardOutput.ReadToEndAsync();
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            if (error.Contains("User canceled", StringComparison.OrdinalIgnoreCase))
            {
                throw new OperationCanceledException("Dialog canceled.");
            }

            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? "AppleScript dialog failed." : error.Trim());
        }

        return output.Trim();
    }

    private static string EscapeAppleScriptString(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}

sealed class CertificateFontResolver : IFontResolver
{
    private const string QuattrocentoFaceName = "Certificate-Quattrocento-Regular";
    private const string OpenSansBoldFaceName = "Certificate-OpenSans-Bold";
    private const string OpenSansRegularFaceName = "Certificate-OpenSans-Regular";

    private static readonly object SyncLock = new();
    private static bool _registered;

    private readonly Dictionary<string, byte[]> _fonts;

    private CertificateFontResolver(string fontDirectoryPath)
    {
        _fonts = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [QuattrocentoFaceName] = LoadFontBytes(fontDirectoryPath, "Quattrocento-Regular.ttf"),
            [OpenSansBoldFaceName] = LoadFontBytes(fontDirectoryPath, "OpenSans-Bold.ttf"),
            [OpenSansRegularFaceName] = LoadFontBytes(fontDirectoryPath, "OpenSans-Regular.ttf")
        };
    }

    public static void Register(string fontDirectoryPath)
    {
        lock (SyncLock)
        {
            if (_registered)
            {
                return;
            }

            GlobalFontSettings.FontResolver = new CertificateFontResolver(fontDirectoryPath);
            _registered = true;
        }
    }

    public byte[]? GetFont(string faceName)
    {
        return _fonts.TryGetValue(faceName, out var fontBytes) ? fontBytes : null;
    }

    public string DefaultFontName => QuattrocentoFaceName;

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        if (isItalic)
        {
            throw new NotSupportedException("Italic fonts are not used by this certificate generator.");
        }

        if (familyName.Equals(CertificateLayout.NameFontFamily, StringComparison.OrdinalIgnoreCase))
        {
            return new FontResolverInfo(QuattrocentoFaceName);
        }

        if (familyName.Equals(CertificateLayout.ProgramFontFamily, StringComparison.OrdinalIgnoreCase) ||
            familyName.Equals(CertificateLayout.FooterFontFamily, StringComparison.OrdinalIgnoreCase))
        {
            return new FontResolverInfo(isBold ? OpenSansBoldFaceName : OpenSansRegularFaceName);
        }

        throw new InvalidOperationException($"Unsupported font family requested: {familyName}");
    }

    private static byte[] LoadFontBytes(string fontDirectoryPath, string fileName)
    {
        var fontPath = Path.Combine(fontDirectoryPath, fileName);
        if (!File.Exists(fontPath))
        {
            throw new FileNotFoundException($"Required font file not found: {fontPath}");
        }

        return File.ReadAllBytes(fontPath);
    }
}
