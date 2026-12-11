namespace MediaLib.Web.Client.Services;

public enum TypeToast { Succes, Erreur, Info }

public sealed record Toast(Guid Id, TypeToast Type, string Message);

/// <summary>Notifications éphémères affichées en haut à droite (composant ToastHost).</summary>
public sealed class ToastService
{
    public event Action? Change;
    public List<Toast> Toasts { get; } = [];

    public void Succes(string message) => Ajouter(TypeToast.Succes, message);
    public void Erreur(string message) => Ajouter(TypeToast.Erreur, message);
    public void Info(string message) => Ajouter(TypeToast.Info, message);

    public void Fermer(Guid id)
    {
        Toasts.RemoveAll(t => t.Id == id);
        Change?.Invoke();
    }

    private void Ajouter(TypeToast type, string message)
    {
        var toast = new Toast(Guid.NewGuid(), type, message);
        Toasts.Add(toast);
        Change?.Invoke();
        _ = Task.Delay(type == TypeToast.Erreur ? 7000 : 4500).ContinueWith(_ => Fermer(toast.Id));
    }
}
