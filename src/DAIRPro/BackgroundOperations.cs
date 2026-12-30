using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace DAIRPro;

internal sealed class BackgroundOperation : IDisposable
{
 readonly Action changed,finished;readonly Action? cancel;bool disposed;
 internal string Text{get;private set;}internal bool Cancelling{get;private set;}
 internal long Started{get;}=Environment.TickCount64;
 internal bool CanCancel=>cancel is not null && !Cancelling;
 internal bool Notify{get;}
 internal BackgroundOperation(string text,Action? cancel,Action changed,Action finished,bool notify=true){Text=text;this.cancel=cancel;this.changed=changed;this.finished=finished;Notify=notify;}
 internal void Report(string text){if(disposed)return;Text=text;changed();}
 internal void Cancel(){if(!CanCancel || disposed)return;Cancelling=true;try{cancel!();}catch(ObjectDisposedException){}changed();}
 public void Dispose(){if(disposed)return;disposed=true;finished();}
}
public partial class MainWindow
{
 readonly List<BackgroundOperation> backgroundOperations=[];StudioDialog? tasksWindow;StackPanel? taskRows;Button? tasksButton;
 readonly System.Windows.Threading.DispatcherTimer taskNoticeDelay=new(){Interval=TimeSpan.FromMilliseconds(400)};
 BackgroundOperation BeginBackgroundOperation(string text,Action? cancel=null,bool notify=true)
 {
  BackgroundOperation? operation=null;operation=new(text,cancel,RefreshBackgroundOperations,()=>{backgroundOperations.Remove(operation!);RefreshBackgroundOperations();},notify);backgroundOperations.Add(operation);RefreshBackgroundOperations();return operation;
 }
 void InitializeBackgroundOperations()
 {
  tasksButton=new Button{Content=Localizer.T("Фоновые задачи"),FontSize=11,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed,Margin=new(12,0,8,0),Padding=new(8,4,8,4)};
  // Transient task notices must not insert a row above every scrolling view.
  // The existing title-bar gap can show/hide status without resizing the body.
  var slot=new Grid{ClipToBounds=true};Grid.SetColumn(slot,1);slot.Children.Add(tasksButton);((Grid)TitleBar.Child).Children.Add(slot);
  System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(tasksButton,true);
  System.Windows.Automation.AutomationProperties.SetName(tasksButton,"Фоновые задачи");tasksButton.Click+=(_,_)=>ShowBackgroundOperations();
  taskNoticeDelay.Tick+=(_,_)=>{taskNoticeDelay.Stop();RefreshBackgroundOperations();};
  var menu=new MenuItem{Header=Localizer.T("Фоновые задачи…")};menu.Click+=(_,_)=>ShowBackgroundOperations();AddButton.ContextMenu.Items.Add(menu);
 }
 void RefreshBackgroundOperations()
 {
  if(!Dispatcher.CheckAccess()){if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(RefreshBackgroundOperations);return;}
  if(closing)return;
  bool noticeable=backgroundOperations.Any(o=>o.Notify && Environment.TickCount64-o.Started>=350);
  if(noticeable || !backgroundOperations.Any(o=>o.Notify))taskNoticeDelay.Stop();else if(!taskNoticeDelay.IsEnabled)taskNoticeDelay.Start();
  if(tasksButton is not null){tasksButton.Visibility=noticeable?Visibility.Visible:Visibility.Collapsed;tasksButton.Content=Localizer.T("Фоновые задачи")+$" · {backgroundOperations.Count}";tasksButton.ToolTip=string.Join("\n",backgroundOperations.Select(o=>o.Text));}
  if(taskRows is null)return;taskRows.Children.Clear();
  if(backgroundOperations.Count==0){taskRows.Children.Add(new TextBlock{Text=Localizer.T("Все фоновые задачи завершены."),Margin=new(0,8,0,8)});return;}
  foreach(var operation in backgroundOperations.ToArray())
  {
   var row=new DockPanel{Margin=new(0,0,0,14)};taskRows.Children.Add(row);
   var cancel=new Button{Content=operation.Cancelling?"Отменяется…":"Отменить",IsEnabled=operation.CanCancel,Padding=new(9,5,9,5),Margin=new(14,0,0,0),VerticalAlignment=VerticalAlignment.Top};DockPanel.SetDock(cancel,Dock.Right);row.Children.Add(cancel);cancel.Click+=(_,_)=>operation.Cancel();
   row.Children.Add(new TextBlock{Text=operation.Text,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
  }
 }
 void ShowBackgroundOperations()
 {
  if(tasksWindow is not null){tasksWindow.Activate();return;}
  tasksWindow=new StudioDialog{Title=Localizer.T("Фоновые задачи — D’AIR Pro"),Owner=UtilityOwner,Width=570,Height=340,MinWidth=400,MinHeight=220};taskRows=new StackPanel{Margin=new(22)};
  tasksWindow.Content=new ScrollViewer{Content=taskRows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};tasksWindow.Closed+=(_,_)=>{tasksWindow=null;taskRows=null;};RefreshBackgroundOperations();tasksWindow.Show();
 }
}
