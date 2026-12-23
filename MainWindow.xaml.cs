using System.Collections.ObjectModel;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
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
        private readonly ModeloCartaService _modeloService = new();

        // Paleta oficial do tema claro do Gerador de Cartas.
        private static SolidColorBrush Brush(byte r, byte g, byte b) =>
            new(Color.FromArgb(255, r, g, b));

        private static readonly SolidColorBrush CorTexto = Brush(23, 47, 54);       // #172F36
        private static readonly SolidColorBrush CorTextoSecundario = Brush(71, 102, 111); // #47666F
        private static readonly SolidColorBrush CorCiano = Brush(0, 160, 194);       // #00A0C2
        private static readonly SolidColorBrush CorFundoSuave = Brush(237, 243, 245); // #EDF3F5
        private static readonly SolidColorBrush CorBorda = Brush(217, 225, 228);      // #D9E1E4
        
        public MainWindow()
        {
            InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            AppWindow.SetIcon("Assets/AppIcon.ico");

            RecordsListView.ItemsSource = _registros;
        }

        private async void ManageModels_Click(object sender, RoutedEventArgs e)
        {
            var modelos = await _modeloService.CarregarAsync();
            var lista = new ListView
            {
                MinWidth = 650,
                MaxHeight = 440,
                SelectionMode = ListViewSelectionMode.None,
                Background = Brush(255, 255, 255),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0)
            };
            var dialog = new ContentDialog
            {
                Title = "Biblioteca de modelos",
                CloseButtonText = "Fechar",
                MaxWidth = 760,
                MinWidth = 680,
                Background = Brush(255, 255, 255),
                Foreground = CorTexto,
                BorderBrush = CorBorda,
                RequestedTheme = ElementTheme.Light,
                XamlRoot = Content.XamlRoot
            };

            async Task AtualizarListaAsync()
            {
                var itens = new List<UIElement>();
                var grupos = modelos
                    .GroupBy(m => m.GrupoId)
                    .Select(g => g.OrderByDescending(m => m.Versao).ToList())
                    .OrderBy(g => g[0].Nome, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var grupo in grupos)
                {
                    var ativo = grupo.FirstOrDefault(m => m.Ativo) ?? grupo[0];
                    var nome = new TextBlock
                    {
                        Text = ativo.Nome,
                        Foreground = CorTexto,
                        FontSize = 14,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                    };
                    var resumo = new TextBlock
                    {
                        Text = $"{ativo.Origem} • {ativo.Categoria} • {grupo.Count} versão(ões) • ativa: v{ativo.Versao}",
                        Foreground = CorTextoSecundario,
                        FontSize = 12
                    };

                    var detalhes = new Button { Content = "Detalhes", Padding = new Thickness(9, 5, 9, 5) };
                    detalhes.Click += async (_, _) =>
                    {
                        var campos = ativo.Placeholders.Count == 0
                            ? "Nenhum placeholder identificado."
                            : string.Join(Environment.NewLine, ativo.Placeholders.Select(p => "• " + p));
                        dialog.Hide();
                        await MostrarAvisoAsync("Detalhes do modelo",
                            $"Nome: {ativo.Nome}\nOrigem: {ativo.Origem}\nCategoria: {ativo.Categoria}\nVersão ativa: v{ativo.Versao}\n\nPlaceholders da versão ativa:\n{campos}");
                        await dialog.ShowAsync();
                    };

                    var renomear = new Button { Content = "Renomear", Padding = new Thickness(9, 5, 9, 5) };
                    renomear.Click += async (_, _) =>
                    {
                        var campo = new TextBox
                        {
                            Header = "Nome de exibição",
                            Text = ativo.Nome,
                            MinWidth = 360,
                            Background = Brush(255, 255, 255),
                            Foreground = CorTexto,
                            BorderBrush = CorBorda
                        };
                        var edicao = new ContentDialog
                        {
                            Title = "Renomear modelo",
                            Content = campo,
                            PrimaryButtonText = "Salvar",
                            CloseButtonText = "Cancelar",
                            DefaultButton = ContentDialogButton.Primary,
                            Background = Brush(255, 255, 255),
                            Foreground = CorTexto,
                            BorderBrush = CorBorda,
                            RequestedTheme = ElementTheme.Light,
                            XamlRoot = Content.XamlRoot
                        };
                        edicao.PrimaryButtonClick += (_, args) =>
                        {
                            if (string.IsNullOrWhiteSpace(campo.Text)) args.Cancel = true;
                        };
                        dialog.Hide();
                        var resultadoEdicao = await edicao.ShowAsync();
                        if (resultadoEdicao == ContentDialogResult.Primary)
                        {
                            try
                            {
                                await _modeloService.AtualizarNomeAsync(ativo.GrupoId, campo.Text.Trim());
                                modelos = await _modeloService.CarregarAsync();
                                await AtualizarListaAsync();
                            }
                            catch (Exception ex)
                            {
                                await MostrarAvisoAsync("Erro ao renomear", ex.Message);
                            }
                        }
                        await dialog.ShowAsync();
                    };

                    var editar = new Button { Content = "Editar", Padding = new Thickness(9, 5, 9, 5) };
                    editar.Click += async (_, _) =>
                    {
                        var campoNome = new TextBox { Header = "Nome de exibição", Text = ativo.Nome, MinWidth = 380 };
                        var campoOrigem = new ComboBox { Header = "Origem", ItemsSource = new[] { "Caderno", "Despacho" }, SelectedItem = ativo.Origem, MinWidth = 380 };
                        var campoCategoria = new ComboBox
                        {
                            Header = "Categoria",
                            ItemsSource = ativo.Origem == "Despacho"
                                ? new[] { "Improcedência" }
                                : new[] { "Improcedência", "Orçamento", "Suspensão", "Relatório de Ligação" },
                            SelectedItem = ativo.Categoria,
                            MinWidth = 380
                        };
                        campoOrigem.SelectionChanged += (_, _) =>
                        {
                            campoCategoria.ItemsSource = campoOrigem.SelectedItem?.ToString() == "Despacho"
                                ? new[] { "Improcedência" }
                                : new[] { "Improcedência", "Orçamento", "Suspensão", "Relatório de Ligação" };
                            campoCategoria.SelectedIndex = 0;
                        };
                        var edicao = new ContentDialog
                        {
                            Title = "Editar modelo",
                            Content = new StackPanel { Spacing = 12, Children = { campoNome, campoOrigem, campoCategoria } },
                            PrimaryButtonText = "Salvar alterações",
                            CloseButtonText = "Cancelar",
                            DefaultButton = ContentDialogButton.Primary,
                            Background = Brush(255, 255, 255),
                            Foreground = CorTexto,
                            BorderBrush = CorBorda,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                            RequestedTheme = ElementTheme.Light,
                            XamlRoot = Content.XamlRoot
                        };
                        edicao.PrimaryButtonClick += (_, args) =>
                        {
                            if (string.IsNullOrWhiteSpace(campoNome.Text) ||
                                campoOrigem.SelectedItem is null || campoCategoria.SelectedItem is null)
                                args.Cancel = true;
                        };
                        dialog.Hide();
                        var resultado = await edicao.ShowAsync();
                        if (resultado == ContentDialogResult.Primary)
                        {
                            try
                            {
                                await _modeloService.AtualizarDadosAsync(
                                    ativo.GrupoId,
                                    campoNome.Text.Trim(),
                                    campoOrigem.SelectedItem!.ToString()!,
                                    campoCategoria.SelectedItem!.ToString()!);
                                modelos = await _modeloService.CarregarAsync();
                                await AtualizarListaAsync();
                            }
                            catch (Exception ex)
                            {
                                await MostrarAvisoAsync("Erro ao editar modelo", ex.Message);
                            }
                        }
                        await dialog.ShowAsync();
                    };

                    var versoes = new Button { Content = $"Versões ({grupo.Count})", Padding = new Thickness(9, 5, 9, 5) };
                    versoes.Click += async (_, _) =>
                    {
                        var painel = new StackPanel { Spacing = 10 };
                        ContentDialog? janela = null;
                        string? erroVersao = null;
                        foreach (var versao in grupo.OrderByDescending(v => v.Versao))
                        {
                            var linhaVersao = new StackPanel { Spacing = 4 };
                            linhaVersao.Children.Add(new TextBlock
                            {
                                Text = $"Versão {versao.Versao} • {(versao.Ativo ? "Ativa" : "Inativa")} • {versao.DataImportacao:g}",
                                Foreground = CorTexto
                            });
                            var acoesVersao = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
                            if (!versao.Ativo)
                            {
                                var ativar = new Button { Content = "Ativar", Padding = new Thickness(9, 5, 9, 5) };
                                ativar.Click += async (_, _) =>
                                {
                                    try
                                    {
                                        await _modeloService.AtivarVersaoAsync(versao.Id);
                                        modelos = await _modeloService.CarregarAsync();
                                        await AtualizarListaAsync();
                                    }
                                    catch (Exception ex) { erroVersao = ex.Message; }
                                    janela?.Hide();
                                };
                                acoesVersao.Children.Add(ativar);
                            }
                            var excluir = new Button
                            {
                                Content = "Excluir versão",
                                Padding = new Thickness(9, 5, 9, 5),
                                IsEnabled = grupo.Count > 1
                            };
                            excluir.Click += async (_, _) =>
                            {
                                janela?.Hide();
                                var confirmacao = new ContentDialog
                                {
                                    Title = "Excluir versão",
                                    Content = $"Deseja excluir permanentemente a versão {versao.Versao}? Esta ação não pode ser desfeita.",
                                    PrimaryButtonText = "Excluir",
                                    CloseButtonText = "Cancelar",
                                    DefaultButton = ContentDialogButton.Close,
                                    Background = Brush(255, 255, 255),
                                    Foreground = CorTexto,
                                    BorderBrush = CorBorda,
                                    RequestedTheme = ElementTheme.Light,
                                    XamlRoot = Content.XamlRoot
                                };
                                if (await confirmacao.ShowAsync() == ContentDialogResult.Primary)
                                {
                                    try
                                    {
                                        await _modeloService.ExcluirAsync(versao.Id);
                                        modelos = await _modeloService.CarregarAsync();
                                        await AtualizarListaAsync();
                                    }
                                    catch (Exception ex) { erroVersao = ex.Message; }
                                }
                                janela?.Hide();
                            };
                            acoesVersao.Children.Add(excluir);
                            linhaVersao.Children.Add(acoesVersao);
                            painel.Children.Add(linhaVersao);
                        }
                        janela = new ContentDialog
                        {
                            Title = $"Versões — {ativo.Nome}",
                            Content = painel,
                            CloseButtonText = "Fechar",
                            Background = Brush(255, 255, 255),
                            Foreground = CorTexto,
                            BorderBrush = CorBorda,
                            RequestedTheme = ElementTheme.Light,
                            XamlRoot = Content.XamlRoot
                        };
                        dialog.Hide();
                        await janela.ShowAsync();
                        await dialog.ShowAsync();
                        if (!string.IsNullOrWhiteSpace(erroVersao))
                            await MostrarAvisoAsync("Erro ao ativar versão", erroVersao);
                    };

                    EstilizarBotaoSecundario(detalhes);
                    EstilizarBotaoSecundario(versoes);
                    EstilizarBotaoSecundario(editar);
                    EstilizarBotaoSecundario(renomear);
                    var acoes = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { detalhes, versoes, editar, renomear }
                    };
                    var textos = new StackPanel { Spacing = 5, Children = { nome, resumo } };
                    var linha = new Grid { Margin = new Thickness(0, 0, 0, 9), Padding = new Thickness(14) };
                    linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    Grid.SetColumn(textos, 0);
                    Grid.SetColumn(acoes, 1);
                    linha.Children.Add(textos);
                    linha.Children.Add(acoes);
                    itens.Add(new Border
                    {
                        Background = Brush(248, 251, 252),
                        BorderBrush = CorBorda,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Child = linha
                    });
                }

                lista.ItemsSource = itens;
                dialog.Title = $"Modelos cadastrados ({grupos.Count})";
            }
            await AtualizarListaAsync();

            var adicionar = new Button
            {
                Content = "Importar modelo DOCX",
                Background = CorCiano,
                Foreground = Brush(255, 255, 255),
                Padding = new Thickness(14, 9, 14, 9),
                CornerRadius = new CornerRadius(7),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var novaVersao = new Button
            {
                Content = "Importar nova versão",
                Padding = new Thickness(14, 9, 14, 9),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            novaVersao.Click += async (_, _) =>
            {
                var modelosAtivos = modelos.Where(m => m.Ativo).ToList();
                if (modelosAtivos.Count == 0)
                {
                    dialog.Hide();
                    await MostrarAvisoAsync("Nenhum modelo disponível", "Cadastre um modelo antes de importar uma nova versão.");
                    await dialog.ShowAsync();
                    return;
                }

                var selecao = new ComboBox
                {
                    Header = "Modelo que receberá a nova versão",
                    ItemsSource = modelosAtivos,
                    DisplayMemberPath = "Nome",
                    SelectedIndex = 0,
                    MinWidth = 420,
                    Background = Brush(255, 255, 255),
                    Foreground = CorTexto,
                    BorderBrush = CorBorda
                };
                var escolher = new ContentDialog
                {
                    Title = "Selecionar modelo",
                    Content = selecao,
                    PrimaryButtonText = "Continuar",
                    CloseButtonText = "Cancelar",
                    DefaultButton = ContentDialogButton.Primary,
                    Background = Brush(255, 255, 255),
                    Foreground = CorTexto,
                    BorderBrush = CorBorda,
                    RequestedTheme = ElementTheme.Light,
                    XamlRoot = Content.XamlRoot
                };
                dialog.Hide();
                var resultadoEscolha = await escolher.ShowAsync();
                await dialog.ShowAsync();
                if (resultadoEscolha != ContentDialogResult.Primary || selecao.SelectedItem is not ModeloCarta modeloSelecionado)
                    return;

                var pickerVersao = new FileOpenPicker();
                pickerVersao.FileTypeFilter.Add(".docx");
                InitializeWithWindow.Initialize(pickerVersao, WindowNative.GetWindowHandle(this));
                StorageFile? arquivoVersao = await pickerVersao.PickSingleFileAsync();
                if (arquivoVersao is null) return;

                try
                {
                    await _modeloService.AdicionarVersaoAsync(arquivoVersao, modeloSelecionado.GrupoId);
                    modelos = await _modeloService.CarregarAsync();
                    await AtualizarListaAsync();
                }
                catch (Exception ex)
                {
                    dialog.Hide();
                    await MostrarAvisoAsync("Não foi possível importar a nova versão", ex.Message);
                    await dialog.ShowAsync();
                }
            };

            adicionar.Click += async (_, _) =>
            {
                var picker = new FileOpenPicker();
                picker.FileTypeFilter.Add(".docx");
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
                StorageFile? arquivo = await picker.PickSingleFileAsync();
                if (arquivo is null) return;

                var nome = new TextBox
                {
                    Header = "Nome de exibição",
                    PlaceholderText = "Ex.: Orçamento — Extensão de Rede",
                    MinWidth = 440,
                    FontSize = 14,
                    Background = Brush(255, 255, 255),
                    Foreground = CorTexto,
                    BorderBrush = CorBorda,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(10, 7, 10, 7)
                };
                var origem = new ComboBox
                {
                    Header = "Origem do documento",
                    ItemsSource = new[] { "Caderno", "Despacho" },
                    SelectedIndex = 0,
                    MinWidth = 440,
                    Background = Brush(255, 255, 255),
                    Foreground = CorTexto,
                    BorderBrush = CorBorda,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7)
                };
                var categoria = new ComboBox
                {
                    Header = "Categoria",
                    ItemsSource = new[] { "Improcedência", "Orçamento", "Suspensão", "Relatório de Ligação" },
                    SelectedIndex = 0,
                    MinWidth = 440,
                    Background = Brush(255, 255, 255),
                    Foreground = CorTexto,
                    BorderBrush = CorBorda
                };
                origem.SelectionChanged += (_, _) =>
                {
                    categoria.ItemsSource = origem.SelectedItem?.ToString() == "Despacho"
                        ? new[] { "Improcedência" }
                        : new[] { "Improcedência", "Orçamento", "Suspensão", "Relatório de Ligação" };
                    categoria.SelectedIndex = 0;
                };
                var estiloCadastro = new Style(typeof(Button));
                estiloCadastro.Setters.Add(new Setter(Button.BackgroundProperty, CorCiano));
                estiloCadastro.Setters.Add(new Setter(Button.ForegroundProperty, Brush(255, 255, 255)));
                estiloCadastro.Setters.Add(new Setter(Button.BorderBrushProperty, CorCiano));
                estiloCadastro.Setters.Add(new Setter(Button.CornerRadiusProperty, new CornerRadius(7)));
                var cadastro = new ContentDialog
                {
                    Title = "Novo modelo",
                    MaxWidth = 620,
                    PrimaryButtonStyle = estiloCadastro,
                    Content = new StackPanel
                    {
                        Spacing = 16,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = "Defina como este documento será identificado e organizado no aplicativo.",
                                TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                                Foreground = CorTextoSecundario,
                                FontSize = 13,
                                MaxWidth = 440
                            },
                            new Border
                            {
                                Background = Brush(248, 251, 252),
                                BorderBrush = CorBorda,
                                BorderThickness = new Thickness(1),
                                CornerRadius = new CornerRadius(8),
                                Padding = new Thickness(12),
                                Child = new StackPanel
                                {
                                    Spacing = 4,
                                    Children =
                                    {
                                        new TextBlock { Text = "ARQUIVO SELECIONADO", FontSize = 10, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = CorTextoSecundario },
                                        new TextBlock { Text = arquivo.Name, FontSize = 13, Foreground = CorTexto, TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap }
                                    }
                                }
                            },
                            nome,
                            origem,
                            categoria
                        }
                    },
                    PrimaryButtonText = "Salvar modelo",
                    CloseButtonText = "Cancelar",
                    DefaultButton = ContentDialogButton.Primary,
                    Background = Brush(255, 255, 255),
                    Foreground = CorTexto,
                    BorderBrush = CorBorda,
                    RequestedTheme = ElementTheme.Light,
                    XamlRoot = Content.XamlRoot
                };
                cadastro.PrimaryButtonClick += (_, args) =>
                {
                    if (string.IsNullOrWhiteSpace(nome.Text))
                    {
                        nome.Header = "Nome para aparecer no aplicativo — obrigatório";
                        args.Cancel = true;
                    }
                };
                dialog.Hide();
                var resultadoCadastro = await cadastro.ShowAsync();
                await dialog.ShowAsync();
                if (resultadoCadastro != ContentDialogResult.Primary) return;

                try
                {
                    await _modeloService.AdicionarAsync(arquivo, nome.Text.Trim(), origem.SelectedItem?.ToString() ?? "Caderno", categoria.SelectedItem?.ToString() ?? "Improcedência");
                    modelos = await _modeloService.CarregarAsync();
                    await AtualizarListaAsync();
                }
                catch (Exception ex)
                {
                    dialog.Hide();
                    await MostrarAvisoAsync("Não foi possível salvar o modelo", ex.Message);
                    await dialog.ShowAsync();
                }
            };

            EstilizarBotaoPrimario(adicionar);
            EstilizarBotaoSecundario(novaVersao);
            var cabecalho = new StackPanel { Spacing = 5, Children =
            {
                new TextBlock
                {
                    Text = "Gerencie seus documentos",
                    FontSize = 19,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = CorTexto
                },
                new TextBlock
                {
                    Text = "Cadastre modelos DOCX, organize por origem e categoria e controle as versões disponíveis para geração.",
                    TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                    Foreground = CorTextoSecundario,
                    FontSize = 13
                }
            }};
            var acoesTopo = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 9,
                Children = { adicionar, novaVersao }
            };
            var conteudo = new StackPanel { Spacing = 16, Children =
            {
                cabecalho,
                new Border { Height = 1, Background = CorBorda },
                acoesTopo,
                new TextBlock
                {
                    Text = "MODELOS CADASTRADOS",
                    FontSize = 11,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    CharacterSpacing = 1.1,
                    Foreground = CorTextoSecundario,
                    Margin = new Thickness(2, 4, 0, 0)
                },
                lista
            }};
            dialog.Content = conteudo;
            await dialog.ShowAsync();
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
                .Split(new[] { '\r', '\n', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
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

        private static void EstilizarBotaoPrimario(Button botao)
        {
            botao.Background = CorCiano;
            botao.Foreground = Brush(255, 255, 255);
            botao.BorderBrush = CorCiano;
            botao.Padding = new Thickness(13, 8, 13, 8);
            botao.CornerRadius = new CornerRadius(7);
            botao.FontSize = 12;
            botao.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        }

        private static void EstilizarBotaoSecundario(Button botao)
        {
            botao.Background = Brush(255, 255, 255);
            botao.Foreground = CorTexto;
            botao.BorderBrush = CorBorda;
            botao.BorderThickness = new Thickness(1);
            botao.Padding = new Thickness(10, 6, 10, 6);
            botao.CornerRadius = new CornerRadius(7);
            botao.FontSize = 11;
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

namespace gerador_carta
{
public sealed class ModeloCarta
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string GrupoId { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Origem { get; set; } = "Caderno";
    public string Categoria { get; set; } = "Improcedência";
    public string Arquivo { get; set; } = "";
    public int Versao { get; set; } = 1;
    public bool Ativo { get; set; } = true;
    public DateTime DataImportacao { get; set; } = DateTime.Now;
    public List<string> Placeholders { get; set; } = new();
}

public sealed class ModeloCartaService
{
    private readonly string _pastaDados = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "Dados");
    private readonly string _pastaModelos = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "Modelos");
    private string ArquivoJson => Path.Combine(_pastaDados, "modelos.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public async Task<List<ModeloCarta>> CarregarAsync()
    {
        Directory.CreateDirectory(_pastaDados);
        Directory.CreateDirectory(_pastaModelos);
        if (!File.Exists(ArquivoJson)) return new List<ModeloCarta>();
        List<ModeloCarta> modelos;
        await using (var stream = File.OpenRead(ArquivoJson))
            modelos = await JsonSerializer.DeserializeAsync<List<ModeloCarta>>(stream, JsonOptions) ?? new List<ModeloCarta>();

        bool precisaSalvar = false;
        foreach (var modelo in modelos)
        {
            if (string.IsNullOrWhiteSpace(modelo.GrupoId))
            {
                modelo.GrupoId = modelo.Id;
                precisaSalvar = true;
            }
        }
        if (precisaSalvar)
            await SalvarAsync(modelos);
        return modelos;
    }

    public async Task AdicionarAsync(StorageFile origemArquivo, string nome, string origem, string categoria)
    {
        var modelos = await CarregarAsync();
        var placeholders = await ExtrairPlaceholdersAsync(origemArquivo);
        string id = Guid.NewGuid().ToString("N");
        string pastaRelativa = Path.Combine("Modelos", origem, categoria);
        string pastaDestino = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, pastaRelativa);
        Directory.CreateDirectory(pastaDestino);
        string nomeArquivo = $"{id}.docx";
        string destino = Path.Combine(pastaDestino, nomeArquivo);
        using (var input = await origemArquivo.OpenStreamForReadAsync())
        using (var output = new FileStream(destino, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await input.CopyToAsync(output);

        modelos.Add(new ModeloCarta
        {
            Id = id,
            GrupoId = id,
            Nome = nome,
            Origem = origem,
            Categoria = categoria,
            Arquivo = Path.Combine(pastaRelativa, nomeArquivo),
            DataImportacao = DateTime.Now,
            Placeholders = placeholders
        });
        try
        {
            await SalvarAsync(modelos);
        }
        catch
        {
            File.Delete(destino);
            throw;
        }
    }

    private static async Task<List<string>> ExtrairPlaceholdersAsync(StorageFile arquivo)
    {
        using var stream = await arquivo.OpenStreamForReadAsync();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);

        if (archive.GetEntry("word/document.xml") is null)
            throw new InvalidDataException("O arquivo selecionado não parece ser um DOCX válido: documento principal não encontrado.");

        XNamespace wordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var encontrados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in archive.Entries.Where(e =>
            e.FullName.StartsWith("word/", StringComparison.OrdinalIgnoreCase) &&
            e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            using var xmlStream = entry.Open();
            XDocument documento;
            try { documento = XDocument.Load(xmlStream); }
            catch { continue; }

            foreach (var paragrafo in documento.Descendants(wordNs + "p"))
            {
                string texto = string.Concat(paragrafo.Descendants(wordNs + "t").Select(t => t.Value));
                foreach (Match match in Regex.Matches(texto, @"\{\{\s*([^{}]+?)\s*\}\}"))
                {
                    string nome = match.Groups[1].Value.Trim();
                    if (!string.IsNullOrWhiteSpace(nome))
                        encontrados.Add(nome);
                }
            }
        }

        return encontrados.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task AdicionarVersaoAsync(StorageFile arquivo, string grupoId)
    {
        var modelos = await CarregarAsync();
        var grupo = modelos.Where(m => m.GrupoId == grupoId).ToList();
        if (grupo.Count == 0)
            throw new InvalidOperationException("O modelo selecionado não foi encontrado.");

        var modeloBase = grupo.OrderByDescending(m => m.Versao).First();
        var placeholders = await ExtrairPlaceholdersAsync(arquivo);
        string id = Guid.NewGuid().ToString("N");
        string pastaRelativa = Path.Combine("Modelos", modeloBase.Origem, modeloBase.Categoria);
        string pastaDestino = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, pastaRelativa);
        Directory.CreateDirectory(pastaDestino);
        string nomeArquivo = $"{id}.docx";
        string destino = Path.Combine(pastaDestino, nomeArquivo);

        using (var input = await arquivo.OpenStreamForReadAsync())
        using (var output = new FileStream(destino, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await input.CopyToAsync(output);

        foreach (var versao in grupo)
            versao.Ativo = false;

        modelos.Add(new ModeloCarta
        {
            Id = id,
            GrupoId = grupoId,
            Nome = modeloBase.Nome,
            Origem = modeloBase.Origem,
            Categoria = modeloBase.Categoria,
            Arquivo = Path.Combine(pastaRelativa, nomeArquivo),
            Versao = grupo.Max(m => m.Versao) + 1,
            Ativo = true,
            DataImportacao = DateTime.Now,
            Placeholders = placeholders
        });

        try
        {
            await SalvarAsync(modelos);
        }
        catch
        {
            File.Delete(destino);
            throw;
        }
    }

    public async Task AtivarVersaoAsync(string id)
    {
        var modelos = await CarregarAsync();
        var selecionada = modelos.FirstOrDefault(m => m.Id == id)
            ?? throw new InvalidOperationException("A versão selecionada não foi encontrada.");

        foreach (var versao in modelos.Where(m => m.GrupoId == selecionada.GrupoId))
            versao.Ativo = versao.Id == selecionada.Id;

        await SalvarAsync(modelos);
    }

    public async Task AtualizarNomeAsync(string id, string novoNome)
    {
        if (string.IsNullOrWhiteSpace(novoNome))
            throw new ArgumentException("O nome do modelo não pode ficar vazio.", nameof(novoNome));

        var modelos = await CarregarAsync();
        var grupo = modelos.Where(m => m.GrupoId == id).ToList();
        if (grupo.Count == 0)
            throw new InvalidOperationException("O modelo não foi encontrado.");

        foreach (var versao in grupo)
            versao.Nome = novoNome.Trim();

        await SalvarAsync(modelos);
    }

    public async Task AtualizarDadosAsync(string grupoId, string novoNome, string novaOrigem, string novaCategoria)
    {
        if (string.IsNullOrWhiteSpace(novoNome))
            throw new ArgumentException("O nome do modelo não pode ficar vazio.", nameof(novoNome));
        if (novaOrigem is not ("Caderno" or "Despacho"))
            throw new ArgumentException("Origem inválida.", nameof(novaOrigem));
        var categoriasValidas = novaOrigem == "Despacho"
            ? new[] { "Improcedência" }
            : new[] { "Improcedência", "Orçamento", "Suspensão", "Relatório de Ligação" };
        if (!categoriasValidas.Contains(novaCategoria))
            throw new ArgumentException("A categoria selecionada não é válida para esta origem.", nameof(novaCategoria));

        var modelos = await CarregarAsync();
        var grupo = modelos.Where(m => m.GrupoId == grupoId).ToList();
        if (grupo.Count == 0)
            throw new InvalidOperationException("O modelo não foi encontrado.");

        var movimentacoes = new List<(string Origem, string Destino)>();
        try
        {
            foreach (var versao in grupo)
            {
                string caminhoAtual = Path.GetFullPath(Path.Combine(
                    Windows.Storage.ApplicationData.Current.LocalFolder.Path, versao.Arquivo));
                string pastaRelativa = Path.Combine("Modelos", novaOrigem, novaCategoria);
                string pastaNova = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, pastaRelativa);
                Directory.CreateDirectory(pastaNova);
                string destino = Path.Combine(pastaNova, Path.GetFileName(caminhoAtual));
                if (!File.Exists(caminhoAtual))
                    throw new FileNotFoundException("Não foi possível localizar um arquivo DOCX de uma das versões.", caminhoAtual);
                if (File.Exists(destino) && !string.Equals(caminhoAtual, destino, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Já existe um arquivo com o mesmo nome no destino.");

                if (!string.Equals(caminhoAtual, destino, StringComparison.OrdinalIgnoreCase))
                {
                    File.Move(caminhoAtual, destino);
                    movimentacoes.Add((caminhoAtual, destino));
                }
                versao.Arquivo = Path.Combine(pastaRelativa, Path.GetFileName(destino));
                versao.Nome = novoNome.Trim();
                versao.Origem = novaOrigem;
                versao.Categoria = novaCategoria;
            }
            await SalvarAsync(modelos);
        }
        catch
        {
            foreach (var movimento in movimentacoes.AsEnumerable().Reverse())
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(movimento.Origem)!);
                    if (File.Exists(movimento.Destino))
                        File.Move(movimento.Destino, movimento.Origem, true);
                }
                catch { }
            }
            throw;
        }
    }

    public async Task ExcluirAsync(string id)
    {
        var modelos = await CarregarAsync();
        var modelo = modelos.FirstOrDefault(m => m.Id == id)
            ?? throw new InvalidOperationException("O modelo não foi encontrado.");

        modelos.Remove(modelo);
        if (modelo.Ativo)
        {
            var proximaAtiva = modelos
                .Where(m => m.GrupoId == modelo.GrupoId)
                .OrderByDescending(m => m.Versao)
                .FirstOrDefault();
            if (proximaAtiva is not null)
                proximaAtiva.Ativo = true;
        }
        await SalvarAsync(modelos);

        string caminho = Path.GetFullPath(Path.Combine(
            Windows.Storage.ApplicationData.Current.LocalFolder.Path, modelo.Arquivo));
        string raizModelos = Path.GetFullPath(_pastaModelos) + Path.DirectorySeparatorChar;
        if (caminho.StartsWith(raizModelos, StringComparison.OrdinalIgnoreCase) && File.Exists(caminho))
            File.Delete(caminho);
    }

    private async Task SalvarAsync(List<ModeloCarta> modelos)
    {
        Directory.CreateDirectory(_pastaDados);
        string temporario = ArquivoJson + ".tmp";
        await using (var stream = new FileStream(temporario, FileMode.Create, FileAccess.Write, FileShare.None))
            await JsonSerializer.SerializeAsync(stream, modelos, JsonOptions);
        File.Move(temporario, ArquivoJson, true);
    }
}

}
