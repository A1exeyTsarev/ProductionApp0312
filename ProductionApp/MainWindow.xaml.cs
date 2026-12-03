using Microsoft.EntityFrameworkCore;
using ProductionApp.Models;
using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace ProductionApp
{
    public partial class MainWindow : Window
    {
        private const int ProductNameLimit = 200;
        private const int SerialNumberLimit = 100;
        private const int NotesLimit = 6000;
        private const int ServiceNameLimit = 250;
        private static readonly StringComparer ProductNames = StringComparer.Create(CultureInfo.GetCultureInfo("ru-RU"), true);

        private List<Product>? _savedProducts;
        private DateTime? _dateFrom;
        private DateTime? _dateTo;
        private DatePicker? _invalidFilterDate;
        private AppDbContext? _editDb;
        private Product _product = new Product();
        private string _originalActPath = "";
        private bool _changesPending;
        private bool _validationActive;
        private User? _currentUser;

        public MainWindow()
        {
            InitializeComponent();
            ProductStatus.ItemsSource = new[] { Product.DefaultStatus, "Выполнен", "Неремонтопригоден" };
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await ConnectDatabaseAsync();
        }

        private async void RetryDatabase_Click(object sender, RoutedEventArgs e)
        {
            await ConnectDatabaseAsync();
        }

        private async Task ConnectDatabaseAsync()
        {
            RetryDatabaseButton.Visibility = Visibility.Collapsed;
            DatabaseDetails.Visibility = Visibility.Collapsed;
            DatabaseDetails.IsExpanded = false;
            HomeStatus.Text = "Подключение к базе данных…";
            try
            {
                using var db = App.GetDbContext();
                await DatabaseStartup.InitializeAsync(db);
                LoadCurrentUser();
                RefreshProducts();
                RegisterButton.IsEnabled = true;
            }
            catch (Exception exception)
            {
                HomeStatus.Text = "Не удалось подключиться к базе. Попробуйте ещё раз.";
                DatabaseErrorText.Text = exception.GetBaseException().Message;
                DatabaseDetails.Visibility = Visibility.Visible;
                RetryDatabaseButton.Visibility = Visibility.Visible;
            }
        }

        private void LoadCurrentUser()
        {
            using var db = App.GetDbContext();
            _currentUser = db.Users.Include(user => user.Role).AsNoTracking().FirstOrDefault();
            if (_currentUser == null)
            {
                return;
            }

            CurrentUserFullName.Text = $"ФИО: {_currentUser.FullName}";
            CurrentUserPosition.Text = $"Должность: {_currentUser.Position}";
        }

        private void HomeModules_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool compact = e.NewSize.Width < 665;
            RegisterButton.MinHeight = compact ? 44 : 66;
            NextStage.MinHeight = FutureSection.MinHeight = compact ? 32 : 66;
            NextStage.Padding = FutureSection.Padding = compact ? new Thickness(10, 5, 10, 5) : new Thickness(14, 10, 14, 10);
            Grid.SetColumnSpan(RegisterButton, compact ? 6 : 2);
            Grid.SetRow(NextStage, compact ? 1 : 0);
            Grid.SetColumn(NextStage, compact ? 0 : 2);
            Grid.SetColumnSpan(NextStage, compact ? 3 : 2);
            Grid.SetRow(FutureSection, compact ? 1 : 0);
            Grid.SetColumn(FutureSection, compact ? 3 : 4);
            Grid.SetColumnSpan(FutureSection, compact ? 3 : 2);
        }

        private void RegistrationFields_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            RegistrationFields.Columns = e.NewSize.Width < 665 ? 2 : 3;
        }

        private void RegistrationFooter_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool compact = e.NewSize.Width < 640;
            RegistrationFooterLeft.Width = RegistrationFooterRight.Width = compact ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            RegistrationFooterCenter.Width = compact ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            RegistrationFooterTop.Height = compact ? GridLength.Auto : new GridLength(0);
            Grid.SetRow(RegistrationFooterStatus, compact ? 0 : 1);
            Grid.SetColumn(RegistrationFooterStatus, compact ? 0 : 1);
            Grid.SetColumnSpan(RegistrationFooterStatus, compact ? 3 : 1);
            RegistrationFooterStatus.Margin = compact ? new Thickness(0, 0, 0, 8) : new Thickness(5, 0, 5, 0);
        }

        private void RefreshProducts()
        {
            using var db = App.GetDbContext();
            _savedProducts = db.Products.AsNoTracking().ToList();
            SavedProductsPanel.Visibility = Visibility.Visible;
            ApplyProductView();
        }

        private void ApplyProductView()
        {
            if (_savedProducts == null)
            {
                return;
            }

            var products = _savedProducts.Where(item =>
                (!_dateFrom.HasValue || item.ReceivedDate.Date >= _dateFrom.Value) &&
                (!_dateTo.HasValue || item.ReceivedDate.Date <= _dateTo.Value));

            var sorted = SortProducts.SelectedIndex switch
            {
                1 => products.OrderBy(item => item.ReceivedDate),
                2 => products.OrderBy(item => item.Name, ProductNames),
                3 => products.OrderByDescending(item => item.Name, ProductNames),
                _ => products.OrderByDescending(item => item.ReceivedDate)
            };
            var rows = sorted.ThenByDescending(item => item.ProductId).ToList();
            SavedProducts.ItemsSource = rows;
            if (rows.Count > 0)
                HomeStatus.Text = "";
            else if (_savedProducts.Count == 0)
                HomeStatus.Text = "Изделий пока нет.";
            else
                HomeStatus.Text = "За выбранный период изделий нет.";
        }

        private void FilterDate_Invalid(object sender, DatePickerDateValidationErrorEventArgs e)
        {
            _invalidFilterDate = (DatePicker)sender;
            HomeStatus.Text = "Введите дату в формате ДД.ММ.ГГГГ.";
        }

        private void FilterDate_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_invalidFilterDate == sender)
            {
                _invalidFilterDate = null;
            }
        }

        private void ApplyFilters_Click(object sender, RoutedEventArgs e)
        {
            if (_invalidFilterDate != null)
            {
                _invalidFilterDate = null;
                HomeStatus.Text = "Проверьте даты в полях фильтра.";
                return;
            }

            DateTime? from = DateFrom.SelectedDate?.Date;
            DateTime? to = DateTo.SelectedDate?.Date;
            if (from > to)
            {
                HomeStatus.Text = "Начальная дата должна быть раньше конечной или совпадать с ней.";
                return;
            }

            _dateFrom = from;
            _dateTo = to;
            ApplyProductView();
        }

        private void ResetDates_Click(object sender, RoutedEventArgs e)
        {
            DateFrom.SelectedDate = null;
            DateTo.SelectedDate = null;
            _invalidFilterDate = null;
            _dateFrom = null;
            _dateTo = null;
            ApplyProductView();
        }

        private void SortProducts_Changed(object sender, SelectionChangedEventArgs e)
        {
            ApplyProductView();
        }

        private void Register_Click(object sender, RoutedEventArgs e)
        {
            _editDb = App.GetDbContext();
            OpenRegistration(new Product());
        }

        private void OpenProduct_RowDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && sender is DataGridRow { DataContext: Product selected }
                && HomePage.Visibility == Visibility.Visible)
            {
                OpenProduct(selected);
                e.Handled = true;
            }
        }

        private void SavedProducts_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && SavedProducts.SelectedItem is Product selected)
            {
                OpenProduct(selected);
                e.Handled = true;
            }
        }

        private void OpenProduct(Product selected)
        {
            try
            {
                _editDb = App.GetDbContext();
                var product = _editDb.Products
                    .Include(item => item.Components.OrderBy(component => component.Id))
                    .Include(item => item.ServiceWorks.OrderBy(work => work.Id))
                    .AsSplitQuery()
                    .FirstOrDefault(item => item.ProductId == selected.ProductId);
                if (product != null)
                {
                    OpenRegistration(product);
                }
                else
                {
                    CloseRegistration();
                    RefreshProducts();
                }
            }
            catch (Exception exception)
            {
                CloseRegistration();
                HomeStatus.Text = "Не удалось открыть изделие. " + exception.GetBaseException().Message;
            }
        }

        private void OpenRegistration(Product product)
        {
            _product = product;
            _originalActPath = product.ActFilePath;
            ComponentsList.ItemsSource = product.Components;
            WorksList.ItemsSource = product.ServiceWorks;
            RegistrationStatus.Text = "";
            ServiceSaveStatus.Text = "";
            _validationActive = false;
            bool editing = product.ProductId != 0;
            SaveProductButton.Content = editing ? "Сохранить изменения" : "Сохранить";
            CancelProductButton.Content = editing ? "Отменить" : "Отмена";
            ProductStatus.SelectedItem = product.Status;
            RefreshFields();
            RefreshServiceSummary();
            ShowPage(RegistrationPage, "Регистрация изделия");
            RegistrationScroll.ScrollToTop();
            Dispatcher.BeginInvoke(new Action(() => NameFieldButton.Focus()),
                System.Windows.Threading.DispatcherPriority.Input);
        }

        private void ProductStatus_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_editDb != null && ProductStatus.SelectedItem is string status && _product.Status != status)
            {
                _product.Status = status;
                _changesPending = true;
            }
        }

        private void EditField_Click(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            string title = AutomationProperties.GetName(button);
            string? field = button.Tag as string;
            FieldWindow dialog;

            if (field == "Name")
                dialog = new FieldWindow(title, ProductNameLimit, _product.Name);
            else if (field == "Serial")
                dialog = new FieldWindow(title, SerialNumberLimit, _product.SerialNumber);
            else if (field == "Date")
                dialog = new FieldWindow(title, 0, date: _product.ReceivedDate);
            else if (field == "Malfunction")
                dialog = new FieldWindow(title, NotesLimit, _product.MalfunctionDesc, multiline: true, actPath: _product.ActFilePath);
            else if (field == "Inspection")
                dialog = new FieldWindow(title, NotesLimit, _product.ExternalInspection, multiline: true);
            else
                dialog = new FieldWindow(title, NotesLimit, _product.FaultDetection, multiline: true);

            if (!ShowEditor(dialog))
            {
                return;
            }

            if (field == "Name")
                _product.Name = dialog.Value;
            else if (field == "Serial")
                _product.SerialNumber = dialog.Value;
            else if (field == "Date")
                _product.ReceivedDate = dialog.Date.GetValueOrDefault();
            else if (field == "Malfunction")
            {
                _product.MalfunctionDesc = dialog.Value;
                _product.ActFilePath = dialog.ActPath;
            }
            else if (field == "Inspection")
                _product.ExternalInspection = dialog.Value;
            else
                _product.FaultDetection = dialog.Value;

            _changesPending = true;
            RegistrationStatus.Text = "";
            RefreshFields();
        }

        private bool ShowEditor(FieldWindow dialog)
        {
            dialog.Owner = this;
            dialog.Width = Math.Min(dialog.Width, ActualWidth);
            return dialog.ShowDialog() == true;
        }

        private void RefreshFields()
        {
            SetFieldPreview(NameFieldButton, NamePreview, _product.Name);
            SetFieldPreview(SerialFieldButton, SerialPreview, _product.SerialNumber);
            string date = _product.ReceivedDate == DateTime.MinValue
                ? ""
                : _product.ReceivedDate.ToString("dd.MM.yyyy");
            SetFieldPreview(DateFieldButton, DatePreview, date);
            string malfunction = _product.MalfunctionDesc;
            if (_product.ActFilePath.Length > 0)
            {
                string attachment = string.IsNullOrWhiteSpace(_product.MalfunctionDesc) ? "Акт" : "Текст и акт";
                malfunction = attachment + " · " + Path.GetFileName(_product.ActFilePath);
            }
            SetFieldPreview(MalfunctionFieldButton, MalfunctionPreview, malfunction, "Текст или акт");
            SetFieldPreview(InspectionFieldButton, InspectionPreview, _product.ExternalInspection);
            SetFieldPreview(DiagnosticsFieldButton, DiagnosticsPreview, _product.FaultDetection);
            if (_validationActive)
            {
                MarkInvalid(NameFieldButton, string.IsNullOrWhiteSpace(_product.Name));
                MarkInvalid(SerialFieldButton, string.IsNullOrWhiteSpace(_product.SerialNumber));
                MarkInvalid(DateFieldButton, _product.ReceivedDate == DateTime.MinValue);
                MarkInvalid(MalfunctionFieldButton,
                    string.IsNullOrWhiteSpace(_product.MalfunctionDesc) && _product.ActFilePath.Length == 0);
            }
        }

        private static void MarkInvalid(Button button, bool invalid)
        {
            if (invalid)
            {
                button.SetResourceReference(BackgroundProperty, "ErrorSurface");
                button.SetResourceReference(BorderBrushProperty, "ErrorText");
            }
        }

        private static void SetFieldPreview(Button button, TextBlock preview, string value, string emptyText = "Не заполнено")
        {
            bool empty = string.IsNullOrWhiteSpace(value);
            preview.Text = empty ? emptyText : value.ReplaceLineEndings(" ");
            button.SetResourceReference(BackgroundProperty, empty ? "EmptyFieldSurface" : "Surface");
            button.SetResourceReference(BorderBrushProperty, empty ? "EmptyFieldOutline" : "Outline");
        }

        private void RefreshServiceSummary()
        {
            ServiceButton.ToolTip = _product.Components.Count + _product.ServiceWorks.Count > 0
                ? $"Компоненты ({_product.Components.Count}), работы ({_product.ServiceWorks.Count})"
                : null;
        }

        private void SaveProduct_Click(object sender, RoutedEventArgs e)
        {
            if (_editDb == null)
            {
                return;
            }

            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(_product.Name))
                missing.Add("название");
            if (string.IsNullOrWhiteSpace(_product.SerialNumber))
                missing.Add("серийный номер");
            if (_product.ReceivedDate == DateTime.MinValue)
                missing.Add("дату поступления");
            if (missing.Count > 0)
            {
                _validationActive = true;
                RefreshFields();
                ShowPage(RegistrationPage, "Регистрация изделия");
                RegistrationStatus.Text = $"Пожалуйста, заполните: {string.Join(", ", missing)}.";
                if (string.IsNullOrWhiteSpace(_product.Name))
                    NameFieldButton.Focus();
                else if (string.IsNullOrWhiteSpace(_product.SerialNumber))
                    SerialFieldButton.Focus();
                else
                    DateFieldButton.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(_product.MalfunctionDesc) && _product.ActFilePath.Length == 0)
            {
                _validationActive = true;
                RefreshFields();
                ShowPage(RegistrationPage, "Регистрация изделия");
                RegistrationStatus.Text = "Введите описание со слов заказчика или приложите акт неисправности.";
                MalfunctionFieldButton.Focus();
                return;
            }

            try
            {
                if (_product.ActFilePath.Length > 0 && _product.ActFilePath != _originalActPath)
                {
                    string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "ProductionApp", "Acts", Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(folder);
                    string copy = Path.Combine(folder, Path.GetFileName(_product.ActFilePath));
                    File.Copy(_product.ActFilePath, copy);
                    _product.ActFilePath = copy;
                    _originalActPath = copy;
                }

                if (_editDb.Entry(_product).State == EntityState.Detached)
                {
                    _editDb.Products.Add(_product);
                }

                _editDb.SaveChanges();
            }
            catch (Exception exception)
            {
                var status = ServicePage.Visibility == Visibility.Visible ? ServiceSaveStatus : RegistrationStatus;
                status.Text = "Не удалось сохранить изделие. " + exception.GetBaseException().Message;
                return;
            }

            CloseRegistration();
            ShowPage(HomePage, "Главная");
            try
            {
                RefreshProducts();
            }
            catch (Exception exception)
            {
                HomeStatus.Text = "Не удалось обновить таблицу. " + exception.GetBaseException().Message;
            }
        }

        private void Service_Click(object sender, RoutedEventArgs e)
        {
            ServiceSaveStatus.Text = "";
            string name = string.IsNullOrWhiteSpace(_product.Name) ? "Новое изделие" : _product.Name;
            string serial = string.IsNullOrWhiteSpace(_product.SerialNumber) ? "—" : _product.SerialNumber;
            ServiceProduct.Text = $"Изделие: {name}   ·   СН: {serial}";
            ServiceProduct.ToolTip = ServiceProduct.Text;
            ShowPage(ServicePage, "Сервисные работы");
            AddComponentButton.Focus();
        }

        private void AddComponent_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new FieldWindow("Добавить компонент", ServiceNameLimit, requireText: true);
            if (ShowEditor(dialog))
            {
                var component = new ProductComponent { Name = dialog.Value };
                _product.Components.Add(component);
                ComponentsList.SelectedItem = component;
                ComponentsList.ScrollIntoView(component);
                _changesPending = true;
            }
        }

        private void AddWork_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new FieldWindow("Добавить работу", ServiceNameLimit, requireText: true);
            if (ShowEditor(dialog))
            {
                var work = new ProductServiceWork { Name = dialog.Value };
                _product.ServiceWorks.Add(work);
                WorksList.SelectedItem = work;
                WorksList.ScrollIntoView(work);
                _changesPending = true;
            }
        }

        private void RemoveComponent_Click(object sender, RoutedEventArgs e)
        {
            if (ComponentsList.SelectedItem is ProductComponent component)
            {
                _product.Components.Remove(component);
                _changesPending = true;
            }
        }

        private void RemoveWork_Click(object sender, RoutedEventArgs e)
        {
            if (WorksList.SelectedItem is ProductServiceWork work)
            {
                _product.ServiceWorks.Remove(work);
                _changesPending = true;
            }
        }

        private void ServiceSelection_Changed(object sender, SelectionChangedEventArgs e)
        {
            RemoveComponentButton.IsEnabled = ComponentsList.SelectedItem != null;
            RemoveWorkButton.IsEnabled = WorksList.SelectedItem != null;
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            RefreshServiceSummary();
            ShowPage(RegistrationPage, "Регистрация изделия");
            ServiceButton.Focus();
        }

        private void CancelRegistration_Click(object sender, RoutedEventArgs e)
        {
            if (CanLeaveRegistration())
            {
                CloseRegistration();
                ShowPage(HomePage, "Главная");
                RegisterButton.Focus();
            }
        }

        private bool CanLeaveRegistration()
        {
            return !_changesPending || MessageBox.Show(this, "Выйти без сохранения изменений?",
                "Регистрация изделия", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        private void CloseRegistration()
        {
            _editDb?.Dispose();
            _editDb = null;
            _changesPending = false;
            _validationActive = false;
        }

        private void ShowPage(FrameworkElement page, string title)
        {
            HomePage.Visibility = page == HomePage ? Visibility.Visible : Visibility.Collapsed;
            RegistrationPage.Visibility = page == RegistrationPage ? Visibility.Visible : Visibility.Collapsed;
            ServicePage.Visibility = page == ServicePage ? Visibility.Visible : Visibility.Collapsed;
            PageTitle.Text = title;
            ServiceProduct.Visibility = page == ServicePage ? Visibility.Visible : Visibility.Collapsed;
            BackButton.Visibility = page == ServicePage ? Visibility.Visible : Visibility.Collapsed;
            BackButton.Content = "К регистрации";
        }

        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (CanLeaveRegistration())
            {
                CloseRegistration();
            }
            else
            {
                e.Cancel = true;
            }
        }
    }
}