using System.Collections.ObjectModel;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace gerador_carta
{
    public sealed partial class MainWindow : Window
    {
        private readonly ObservableCollection<RegistroEntrada> _registros = new();

        // Paleta oficial do tema claro do Gerador de Cartas.
        private static SolidColorBrush Brush(byte r, byte g, byte b) =>
            new(Color.FromArgb(255, r, g, b));

        private static readonly SolidColorBrush CorTexto = Brush(23, 47, 54);       // #172F36
        private static readonly SolidColorBrush CorTextoSecundario = Brush(71, 102, 111); // #47666F
        private static readonly SolidColorBrush CorCiano = Brush(0, 160, 194);       // #00A0C2
        private static readonly SolidColorBrush CorFundoSuave = Brush(237, 243, 245); // #EDF3F5
        private static readonly SolidColorBrush CorBorda = Brush(217, 225, 228);      // #D9E1E4
        private static readonly SolidColorBrush CorLaranja = Brush(243, 112, 33);     // #F37021

        public MainWindow()
        {
            InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            AppWindow.SetIcon("Assets/AppIcon.ico");

            RecordsListView.ItemsSource = _registros;
        }

        private async void AddRecords_Click(object sender, RoutedEventArgs e)
        {
            var tipoRegistro = new ComboBox
            {
                Header = "Tipo de identificador",
                ItemsSource = new[] { "OS", "OBRA" },
                SelectedIndex = 0,
                MinWidth = 320,
                Background = Brush(255, 255, 255),
                Foreground = CorTexto,
                BorderBrush = CorBorda
            };

            var identificadores = new TextBox
            {
                Header = "Identificadores",
                PlaceholderText = "Digite ou cole um identificador por linha",
                AcceptsReturn = true,
                TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                Height = 150,
                MinWidth = 420,
                Background = Brush(255, 255, 255),
                Foreground = CorTexto,
                BorderBrush = CorBorda
            };
            ScrollViewer.SetVerticalScrollBarVisibility(identificadores, ScrollBarVisibility.Auto);

            var importar = new Button
            {
                Content = "Importar planilha Excel (.xlsx)",
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = Brush(226, 244, 247),
                Foreground = Brush(0, 127, 155),
                BorderBrush = Brush(190, 225, 231),
                Padding = new Thickness(14, 9, 14, 9),
                CornerRadius = new CornerRadius(7)
            };

            importar.Click += async (_, _) =>
            {
                var picker = new FileOpenPicker();
                picker.FileTypeFilter.Add(".xlsx");
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

                StorageFile? file = await picker.PickSingleFileAsync();
                if (file is null) return;

                try
                {
                    var valores = await LerPrimeiraColunaExcelAsync(file);
                    if (valores.Count == 0)
                    {
                        await MostrarAvisoAsync("Nenhum identificador encontrado", "A planilha não contém valores na coluna identificada.");
                        return;
                    }

                    identificadores.Text = string.Join(Environment.NewLine, valores);
                }
                catch (Exception ex)
                {
                    await MostrarAvisoAsync("Não foi possível importar a planilha", ex.Message);
                }
            };

            var instrucao = new TextBlock
            {
                Text = "Informe os números manualmente ou carregue uma planilha. Você pode adicionar vários registros de uma vez.",
                TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                MaxWidth = 440,
                Foreground = CorTextoSecundario,
                FontSize = 13
            };

            var conteudo = new StackPanel
            {
                Spacing = 14,
                Children = { instrucao, tipoRegistro, identificadores, importar }
            };

            var estiloBotaoPrimario = new Style(typeof(Button));
            estiloBotaoPrimario.Setters.Add(new Setter(Button.BackgroundProperty, CorCiano));
            estiloBotaoPrimario.Setters.Add(new Setter(Button.ForegroundProperty, Brush(255, 255, 255)));
            estiloBotaoPrimario.Setters.Add(new Setter(Button.BorderBrushProperty, CorCiano));
            estiloBotaoPrimario.Setters.Add(new Setter(Button.CornerRadiusProperty, new CornerRadius(7)));

            var dialog = new ContentDialog
            {
                Title = "Adicionar registros",
                Content = conteudo,
                PrimaryButtonText = "Adicionar à lista",
                CloseButtonText = "Cancelar",
                DefaultButton = ContentDialogButton.Primary,
                PrimaryButtonStyle = estiloBotaoPrimario,
                Background = Brush(255, 255, 255),
                Foreground = CorTexto,
                BorderBrush = CorBorda,
                RequestedTheme = ElementTheme.Light,
                XamlRoot = Content.XamlRoot
            };

            dialog.PrimaryButtonClick += (_, args) =>
            {
                var itens = SepararIdentificadores(identificadores.Text);
                if (itens.Count == 0)
                {
                    args.Cancel = true;
                    identificadores.Header = "Identificadores — informe pelo menos um valor";
                    return;
                }

                string tipo = tipoRegistro.SelectedItem?.ToString() ?? "OS";
                foreach (string item in itens)
                {
                    if (!_registros.Any(r => r.Type == tipo && r.Identifier.Equals(item, StringComparison.OrdinalIgnoreCase)))
                        _registros.Add(new RegistroEntrada(tipo, item));
                }

                AtualizarEstadoLista();
            };

            await dialog.ShowAsync();
        }

        private static List<string> SepararIdentificadores(string texto)
        {
            return texto
                .Split(new[] { '\\r', '\\n', ',', ';', '\\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void AtualizarEstadoLista()
        {
            RecordsCountText.Text = _registros.Count == 1 ? "1 registro" : $"{_registros.Count} registros";
            EmptyState.Visibility = _registros.Count == 0
                ? Microsoft.UI.Xaml.Visibility.Visible
                : Microsoft.UI.Xaml.Visibility.Collapsed;
        }

        private async Task<List<string>> LerPrimeiraColunaExcelAsync(StorageFile file)
        {
            using var stream = await file.OpenStreamForReadAsync();
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);

            var sheetEntry = archive.GetEntry("xl/worksheets/sheet1.xml")
                ?? throw new InvalidDataException("Não encontrei a primeira planilha dentro do arquivo .xlsx.");

            var sharedStrings = new List<string>();
            var sharedEntry = archive.GetEntry("xl/sharedStrings.xml");
            if (sharedEntry is not null)
            {
                using var sharedStream = sharedEntry.Open();
                var sharedDoc = XDocument.Load(sharedStream);
                XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                sharedStrings = sharedDoc.Root?
                    .Elements(ns + "si")
                    .Select(si => string.Concat(si.Descendants(ns + "t").Select(t => t.Value)))
                    .ToList() ?? new List<string>();
            }

            using var sheetStream = sheetEntry.Open();
            var sheet = XDocument.Load(sheetStream);
            XNamespace mainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var rows = sheet.Descendants(mainNs + "row").ToList();
            if (rows.Count == 0) return new List<string>();

            string GetCellValue(XElement cell)
            {
                string raw = cell.Element(mainNs + "v")?.Value ?? string.Empty;
                if ((string?)cell.Attribute("t") == "s" && int.TryParse(raw, out int index) &&
                    index >= 0 && index < sharedStrings.Count)
                    return sharedStrings[index];

                if ((string?)cell.Attribute("t") == "inlineStr")
                    return string.Concat(cell.Descendants(mainNs + "t").Select(t => t.Value));

                return raw;
            }

            var firstRowCells = rows[0].Elements(mainNs + "c").ToList();
            int columnIndex = 0;
            var header = firstRowCells.FirstOrDefault(c =>
            {
                string value = GetCellValue(c).Trim().ToUpperInvariant();
                return value is "OS" or "NUMOS" or "NUM_OS" or "OBRA" or "NÚMERO OS";
            });

            if (header is not null)
            {
                string reference = (string?)header.Attribute("r") ?? "A1";
                columnIndex = ColumnNumber(reference);
            }

            var values = new List<string>();
            foreach (var row in rows)
            {
                var cell = row.Elements(mainNs + "c")
                    .FirstOrDefault(c => ColumnNumber((string?)c.Attribute("r") ?? "A1") == columnIndex);

                if (cell is null) continue;
                string value = GetCellValue(cell).Trim();
                if (string.IsNullOrWhiteSpace(value)) continue;

                if (row == rows[0] && header is not null) continue;
                values.Add(value);
            }

            return values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static int ColumnNumber(string cellReference)
        {
            int result = 0;
            foreach (char c in cellReference.TakeWhile(char.IsLetter))
                result = result * 26 + char.ToUpperInvariant(c) - 'A' + 1;
            return result - 1;
        }

        private async Task MostrarAvisoAsync(string titulo, string mensagem)
        {
            var dialog = new ContentDialog
            {
                Title = titulo,
                Content = new TextBlock
                {
                    Text = mensagem,
                    TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                    Foreground = CorTextoSecundario
                },
                CloseButtonText = "Fechar",
                Background = Brush(255, 255, 255),
                Foreground = CorTexto,
                BorderBrush = CorBorda,
                RequestedTheme = ElementTheme.Light,
                XamlRoot = Content.XamlRoot
            };
            await dialog.ShowAsync();
        }
    }

    public sealed class RegistroEntrada
    {
        public string Type { get; }
        public string Identifier { get; }

        public RegistroEntrada(string type, string identifier)
        {
            Type = type;
            Identifier = identifier;
        }
    }
}