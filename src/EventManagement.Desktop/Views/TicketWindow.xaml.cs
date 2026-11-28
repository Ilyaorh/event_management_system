using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using EventManagement.Core.Contracts;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class TicketWindow : Window
{
    public TicketWindow(TicketDto ticket, string participant, string eventTitle)
    {
        InitializeComponent();
        EventText.Text = eventTitle;
        NameText.Text = participant;
        CodeText.Text = ticket.UniqueCode;
        StatusText.Text = Texts.TicketStatus(ticket.Status);
        StatusText.Foreground = (System.Windows.Media.Brush)FindResource(ticket.Status == "Active" ? "PositiveBrush" : "MutedBrush");
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(ticket.QrCodeImage);
        image.EndInit();
        Qr.Source = image;
    }
}
