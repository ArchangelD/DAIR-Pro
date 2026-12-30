using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Data;

namespace DAIRPro;
internal sealed partial class ArtworkWindow
{
 bool transferImporting,transferClosed;
 string TransferHint=>Localizer.Phrase("Перетащите изображение или в браузере выберите «Копировать изображение» → Ctrl+V.","Drop an image or choose Copy image in the browser → Ctrl+V.");
 void InitializeArtworkTransfer(Border frame)
 {
  AllowDrop=true;AddHandler(PreviewDragEnterEvent,new DragEventHandler(ArtworkDragOver),true);AddHandler(PreviewDragOverEvent,new DragEventHandler(ArtworkDragOver),true);AddHandler(PreviewDropEvent,new DragEventHandler(ArtworkDrop),true);
  PreviewKeyDown+=ArtworkPasteKey;Closed+=(_,_)=>transferClosed=true;
  frame.ToolTip=TransferHint;frame.Child=null;
  var preview=new Grid();preview.Children.Add(Preview);
  var hint=new TextBlock{Name="ArtworkTransferHint",Text=TransferHint,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,FontSize=12,Margin=new(12),IsHitTestVisible=false};
  hint.SetResourceReference(ForegroundProperty,"Muted");var style=new Style(typeof(TextBlock));style.Setters.Add(new Setter(VisibilityProperty,Visibility.Collapsed));var empty=new DataTrigger{Binding=new Binding(nameof(Image.Source)){Source=Preview},Value=null};empty.Setters.Add(new Setter(VisibilityProperty,Visibility.Visible));style.Triggers.Add(empty);hint.Style=style;preview.Children.Add(hint);frame.Child=preview;
 }
 static bool TextTarget(DependencyObject? node)
 {
  while(node!=null){if(node is TextBoxBase)return true;node=node is Visual or System.Windows.Media.Media3D.Visual3D?VisualTreeHelper.GetParent(node):node is FrameworkContentElement content?content.Parent:LogicalTreeHelper.GetParent(node);}return false;
 }
 void TransferUnavailable(){if(Status.Text!=TransferHint)Status.Text=TransferHint;}
 ArtworkTransfer.Payload? CaptureArtwork(IDataObject? data)
 {
  try{var payload=ArtworkTransfer.Capture(data);if(payload is null)TransferUnavailable();return payload;}
  catch(Exception e)when(e is not OutOfMemoryException and not OperationCanceledException){Status.Text=Localizer.Phrase("Не удалось принять изображение: ","Could not accept the image: ")+e.Message+" "+TransferHint;return null;}
 }
 void ArtworkDragOver(object sender,DragEventArgs e)
 {
  bool image=ArtworkTransfer.OffersImage(e.Data);
  if(!image&&TextTarget(e.OriginalSource as DependencyObject)&&ArtworkTransfer.HasText(e.Data))return;
  e.Handled=true;e.Effects=!saving&&image&&(e.AllowedEffects&DragDropEffects.Copy)!=0?DragDropEffects.Copy:DragDropEffects.None;
  if(!image&&!saving)TransferUnavailable();
 }
 async void ArtworkDrop(object sender,DragEventArgs e)
 {
  if(!ArtworkTransfer.OffersImage(e.Data)&&TextTarget(e.OriginalSource as DependencyObject)&&ArtworkTransfer.HasText(e.Data))return;
  e.Handled=true;e.Effects=DragDropEffects.None;if(saving||(e.AllowedEffects&DragDropEffects.Copy)==0){if(!saving)TransferUnavailable();return;}
  // Snapshot the data object before the OLE drop event returns; asynchronous
  // decoding works from the owned bytes, frozen bitmap or explicitly selected path.
  var payload=CaptureArtwork(e.Data);if(payload is null)return;e.Effects=DragDropEffects.Copy;await ImportArtworkAsync(payload,Localizer.Phrase("Перетащенное изображение","Dropped image"));
 }
 async void ArtworkPasteKey(object sender,KeyEventArgs e)
 {
  if(e.Key!=Key.V||Keyboard.Modifiers!=ModifierKeys.Control)return;
  bool text=TextTarget(e.OriginalSource as DependencyObject);IDataObject? data;
  try{data=Clipboard.GetDataObject();}catch(Exception ex)when(ex is not OutOfMemoryException){if(text)return;e.Handled=true;Status.Text=TransferHint;return;}
  if(text&&ArtworkTransfer.HasText(data))return; // preserve the normal TextBox paste command
  e.Handled=true;await PasteArtworkAsync(data,false);
 }
 // Also used by isolated tests, never touches the real clipboard itself.
 internal async Task<bool> PasteArtworkAsync(IDataObject? data,bool textFocus)
 {
  if(textFocus&&ArtworkTransfer.HasText(data))return false;
  if(saving||transferClosed)return true;var payload=CaptureArtwork(data);if(payload!=null)await ImportArtworkAsync(payload,Localizer.Phrase("Изображение из буфера обмена","Image from clipboard"));return true;
 }
 internal async Task<bool> DropArtworkAsync(IDataObject? data)
 {
  if(saving||transferClosed)return false;var payload=CaptureArtwork(data);return payload is not null&&await ImportArtworkAsync(payload,Localizer.Phrase("Перетащенное изображение","Dropped image"));
 }
 async Task<bool> ImportArtworkAsync(ArtworkTransfer.Payload payload,string origin)
 {
  if(saving||transferClosed)return false;
  request?.Cancel();request?.Dispose();request=new();int version=++requestVersion;var token=request.Token;
  transferImporting=true;SetSearching(true);searchButton.Content=Localizer.Phrase("Отменить загрузку","Cancel loading");progress.Visibility=Visibility.Visible;SaveButton.IsEnabled=false;
  Status.Text=Localizer.Phrase("Читаю изображение…","Reading image…");
  try
  {
   var image=await payload.DecodeAsync(token);if(version!=requestVersion||token.IsCancellationRequested||transferClosed)return false;
   suppressSelection=true;Results.SelectedItem=null;suppressSelection=false;lookupStatus="";Choose(image,origin);return true;
  }
  catch(OperationCanceledException){if(version==requestVersion&&!transferClosed)Status.Text=Localizer.Phrase("Загрузка отменена.","Loading canceled.");return false;}
  catch(Exception ex)when(ex is not OutOfMemoryException){if(version==requestVersion&&!transferClosed)Status.Text=Localizer.Phrase("Не удалось прочитать изображение: ","Could not read the image: ")+ex.Message;return false;}
  finally{if(version==requestVersion&&!transferClosed){transferImporting=false;progress.Visibility=Visibility.Collapsed;SetSearching(false);SaveButton.IsEnabled=ChosenImage is not null;}}
 }
}