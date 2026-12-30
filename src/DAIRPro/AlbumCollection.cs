using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
namespace DAIRPro;
internal sealed class AlbumCollection:ObservableCollection<AlbumCard>
{
 internal void Replace(IEnumerable<AlbumCard> cards)
 {
  var values=cards.ToList();Items.Clear();foreach(var card in values)Items.Add(card);
  OnPropertyChanged(new(nameof(Count)));OnPropertyChanged(new("Item[]"));OnCollectionChanged(new(NotifyCollectionChangedAction.Reset));
 }
}
