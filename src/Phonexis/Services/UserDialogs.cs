using System.Windows;

namespace Phonexis.Services;

/// <summary>Questions and notices raised by the view model, behind an interface so its decisions can be tested.</summary>
public interface IUserDialogs
{
    /// <summary>Yes/No question; true on Yes.</summary>
    bool Confirm(string message);
    void Warn(string message);
}

public class UserDialogs : IUserDialogs
{
    public bool Confirm(string message) =>
        MessageBox.Show(message, I18n.Instance["Confirm"], MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void Warn(string message) =>
        MessageBox.Show(message, I18n.Instance["Warning"], MessageBoxButton.OK, MessageBoxImage.Warning);
}
