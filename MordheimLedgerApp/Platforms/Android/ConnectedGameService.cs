using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp;

/// <summary>Service au premier plan d'une partie connectée (décision 15) : sa notification « Partie connectée en cours »
/// garde la connexion pendant la veille et empêche Android de tuer l'appli (indispensable à l'hôte, utile aux invités).
/// Type connectedDevice : Android 14 l'exige, avec FOREGROUND_SERVICE_CONNECTED_DEVICE et une permission préalable de ce
/// type, ici CHANGE_WIFI_MULTICAST_STATE (déjà déclarée pour la découverte des parties).</summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeConnectedDevice)]
public sealed class ConnectedGameService : Service
{
    public const int NotificationId = 4782;
    private const string ChannelId = "connected_game";

    /// <summary>Texte de la notification, posé par AndroidConnectedGameNotice avant de démarrer ou de mettre à jour.</summary>
    internal static string Title { get; set; } = string.Empty;
    internal static string Text { get; set; } = string.Empty;

    /// <summary>Instance passée au premier plan et pas encore arrêtée, null sinon. Une instance plutôt qu'un booléen :
    /// l'OnDestroy d'une instance arrêtée, s'il arrive après le redémarrage d'une nouvelle, ne doit pas l'effacer.</summary>
    private static ConnectedGameService? _foreground;

    /// <summary>Vrai une fois StartForeground appelé, faux dès que l'arrêt est demandé : le service peut alors être arrêté
    /// par StopService, et sa notification mise à jour.</summary>
    public static bool IsRunning => _foreground is not null;

    /// <summary>Arrêt du service au premier plan demandé (Hide) : n'est plus compté comme en marche dès maintenant, sans
    /// attendre OnDestroy - une partie lancée entre-temps le redémarre au lieu de croire qu'il tourne encore.</summary>
    internal static void MarkStopping() => _foreground = null;

    /// <summary>Arrêt demandé (Hide) pendant que le démarrage était en cours : OnStartCommand passe quand même au premier
    /// plan, puis s'arrête. Un service lancé par StartForegroundService et arrêté avant StartForeground fait planter
    /// l'appli (Android 9+, « did not then call Service.startForeground() »).</summary>
    internal static bool StopRequested { get; set; }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        // StartForeground d'abord, toujours : ni l'arrêt demandé ni une notification mal construite ne l'évitent.
        if (NotificationOrFallback() is not { } notification)
        {
            // Aucune notification possible : StartForeground ne peut pas être appelé. Android peut alors fermer l'appli
            // (« did not then call Service.startForeground() ») ; chemin jugé impossible en pratique, la notification
            // minimale n'ayant qu'une icône.
            MarkStopping();
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
                StartForeground(NotificationId, notification, ForegroundService.TypeConnectedDevice);
            else
                StartForeground(NotificationId, notification);
            _foreground = this;
        }
        catch (Exception ex)
        {
            // Refusé par le système (permission manquante, appli en arrière-plan) : la partie continue, sans notification.
            CrashLogger.LogException("ConnectedGameService.OnStartCommand", ex);
            // Le système a refusé le premier plan : le service s'arrête, la partie continue sans lui.
            MarkStopping();
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        if (StopRequested)
        {
            StopRequested = false;
            StopForegroundAndSelf();
        }
        // Appli tuée malgré tout : la partie est perdue avec elle, inutile de relancer le service seul.
        return StartCommandResult.NotSticky;
    }

    private void StopForegroundAndSelf()
    {
        MarkStopping();
        StopForeground(StopForegroundFlags.Remove);
        StopSelf();
    }

    /// <summary>Notification complète, sinon minimale (icône seule) : de quoi appeler StartForeground quand même. Null si
    /// même la minimale ne se construit pas ; aucune exception ne sort.</summary>
    private Notification? NotificationOrFallback()
    {
        try
        {
            return BuildNotification(this);
        }
        catch (Exception ex)
        {
            CrashLogger.LogException("ConnectedGameService.BuildNotification", ex);
        }
        try
        {
            var builder = new NotificationCompat.Builder(this, ChannelId);
            builder.SetSmallIcon(Resource.Mipmap.appicon_foreground);
            return builder.Build();
        }
        catch (Exception ex)
        {
            CrashLogger.LogException("ConnectedGameService.MinimalNotification", ex);
            return null;
        }
    }

    public override void OnDestroy()
    {
        // Seulement si c'est encore elle : une instance redémarrée depuis garde sa place.
        if (_foreground == this) _foreground = null;
        base.OnDestroy();
    }

    internal static Notification BuildNotification(Context context)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26)
            && context.GetSystemService(NotificationService) is NotificationManager manager
            && manager.GetNotificationChannel(ChannelId) is null)
        {
            // Importance basse : ni son ni bandeau, la notification reste dans le tiroir.
            manager.CreateNotificationChannel(new NotificationChannel(ChannelId,
                LocalizationService.Instance["LobbyNoticeChannel"], NotificationImportance.Low));
        }
        // Toucher la notification rouvre l'appli là où elle en était (MainActivity en SingleTask).
        var open = new Intent(context, typeof(MainActivity))
            .SetAction(Intent.ActionMain)
            .AddCategory(Intent.CategoryLauncher);
        var pending = PendingIntent.GetActivity(context, 0, open, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        // Les setters liés renvoient un Builder nullable : appelés un par un plutôt qu'enchaînés.
        var builder = new NotificationCompat.Builder(context, ChannelId);
        builder.SetSmallIcon(Resource.Mipmap.appicon_foreground);
        builder.SetContentTitle(Title);
        builder.SetContentText(Text);
        builder.SetContentIntent(pending);
        builder.SetOngoing(true);
        builder.SetOnlyAlertOnce(true);
        builder.SetPriority(NotificationCompat.PriorityLow);
        builder.SetForegroundServiceBehavior(NotificationCompat.ForegroundServiceImmediate);
        return builder.Build() ?? throw new InvalidOperationException("Notification non construite");
    }
}

/// <summary>IConnectedGameNotice sous Android : démarre ConnectedGameService, met à jour sa notification, l'arrête.
/// La permission POST_NOTIFICATIONS (Android 13+) est demandée une fois, au premier lancement d'une partie connectée ;
/// refusée, la partie marche quand même, sans notification visible.</summary>
public sealed class AndroidConnectedGameNotice : IConnectedGameNotice
{
    private const string PermissionAskedKey = "lobby_notice_permission_asked";

    public void Show(string hostName, int players)
    {
        var text = string.Format(LocalizationService.Instance[players == 1 ? "LobbyNoticeTextOne" : "LobbyNoticeText"], hostName, players);
        if (ConnectedGameService.IsRunning && text == ConnectedGameService.Text) return;
        ConnectedGameService.Title = LocalizationService.Instance["LobbyNoticeTitle"];
        ConnectedGameService.Text = text;
        var context = Android.App.Application.Context;
        try
        {
            if (ConnectedGameService.IsRunning)
                Refresh(context);
            else
            {
                AskPermissionOnce();
                ConnectedGameService.StopRequested = false;
                ContextCompat.StartForegroundService(context, new Intent(context, typeof(ConnectedGameService)));
            }
        }
        catch (Exception ex)
        {
            // Démarrage refusé (appli en arrière-plan sous Android 12+) : la partie continue sans notification.
            CrashLogger.LogException("AndroidConnectedGameNotice.Show", ex);
        }
    }

    /// <summary>Déjà au premier plan : arrêté tout de suite. Démarrage encore en cours (Héberger puis Quitter aussitôt) :
    /// pas de StopService, qui ferait planter l'appli ; le service s'arrête de lui-même après son StartForeground.</summary>
    public void Hide()
    {
        if (!ConnectedGameService.IsRunning)
        {
            ConnectedGameService.StopRequested = true;
            return;
        }
        ConnectedGameService.MarkStopping();
        var context = Android.App.Application.Context;
        context.StopService(new Intent(context, typeof(ConnectedGameService)));
    }

    private static void Refresh(Context context) =>
        NotificationManagerCompat.From(context)?.Notify(ConnectedGameService.NotificationId, ConnectedGameService.BuildNotification(context));

    private static void AskPermissionOnce()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33) || Preferences.Default.Get(PermissionAskedKey, false)) return;
        Preferences.Default.Set(PermissionAskedKey, true);
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                // Accordée après le démarrage du service : la notification déjà postée n'était pas visible, on la reposte.
                if (await Permissions.RequestAsync<Permissions.PostNotifications>() == PermissionStatus.Granted
                    && ConnectedGameService.IsRunning)
                    Refresh(Android.App.Application.Context);
            }
            catch (Exception ex)
            {
                // Lambda async = async void : une exception non rattrapée fermerait l'appli.
                CrashLogger.LogException("AndroidConnectedGameNotice.AskPermissionOnce", ex);
            }
        });
    }
}
