using System.Windows.Controls;
using ImoutoRebirth.Tori.Services;

namespace ImoutoRebirth.Tori.UI.Steps;

public partial class AccountsStepControl : UserControl
{
    public AccountsStepControl(AccountsStepViewModel viewModel)
    {
        InitializeComponent();

        DataContext = viewModel;

        var header = RestoreSession.Current?.Header;

        Loaded += (_, _) =>
        {
            if (ReferenceEquals(header, RestoreSession.Current?.Header))
                return;

            header = RestoreSession.Current?.Header;
            viewModel.LoadAccounts();
        };
    }
}
