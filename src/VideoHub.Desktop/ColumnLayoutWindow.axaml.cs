using System.Collections.ObjectModel;
using System.Net.Http.Json;
using Avalonia.Controls;
using VideoHub.Core.Library;

namespace VideoHub.Desktop;

public sealed partial class ColumnLayoutWindow : Window
{
    private readonly HttpClient _api=new() { BaseAddress=new Uri("http://127.0.0.1:5080/") };
    private readonly ObservableCollection<LibraryColumn> _available=[];
    private readonly ObservableCollection<LibraryColumn> _selected=[];
    public ColumnLayoutWindow() { InitializeComponent(); AvailableList.ItemsSource=_available; SelectedList.ItemsSource=_selected; }

    public async Task LoadAsync()
    {
        try
        {
            var catalog=await _api.GetFromJsonAsync<List<LibraryColumn>>("api/columns/available") ?? [];
            foreach(var col in catalog) _available.Add(col);
            var layouts=await _api.GetFromJsonAsync<List<ColumnLayout>>("api/columns/layouts") ?? [];
            var layout=layouts.FirstOrDefault(x=>x.IsDefault) ?? layouts.FirstOrDefault();
            if(layout is null)
            {
                LayoutName.Text="Default";
                foreach(var col in catalog.Take(8)) _selected.Add(col with { DisplayIndex=_selected.Count });
            }
            else
            {
                LayoutName.Text=layout.Name;
                foreach(var col in layout.Columns.OrderBy(x=>x.DisplayIndex)) _selected.Add(col);
            }
        }
        catch(Exception ex) { StatusText.Text="Could not load column definitions: "+ex.Message; }
    }

    private void OnAddClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        if(AvailableList.SelectedItem is LibraryColumn col && !_selected.Any(x=>x.Key==col.Key))
            _selected.Add(col with { DisplayIndex=_selected.Count,Visible=true });
    }
    private void OnRemoveClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        if(SelectedList.SelectedItem is LibraryColumn col) _selected.Remove(col);
        Reindex();
    }
    private void OnMoveUpClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e) => Move(-1);
    private void OnMoveDownClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e) => Move(1);
    private void Move(int direction)
    {
        if(SelectedList.SelectedItem is not LibraryColumn col) return;
        var index=_selected.IndexOf(col); var next=index+direction;
        if(next<0 || next>=_selected.Count) return;
        _selected.Move(index,next); Reindex(); SelectedList.SelectedIndex=next;
    }
    private void OnSelectedChanged(object? sender,SelectionChangedEventArgs e)
    {
        if(SelectedList.SelectedItem is LibraryColumn col) { ColumnWidth.Text=col.Width.ToString(); ColumnVisible.IsChecked=col.Visible; }
    }
    private void OnApplyColumnClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        if(SelectedList.SelectedItem is not LibraryColumn col) return;
        var index=_selected.IndexOf(col);
        _selected[index]=col with { Width=double.TryParse(ColumnWidth.Text,out var w)?Math.Clamp(w,40,1200):col.Width, Visible=ColumnVisible.IsChecked==true };
    }
    private async void OnSaveClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        var name=string.IsNullOrWhiteSpace(LayoutName.Text)?"Default":LayoutName.Text.Trim();
        var layout=new ColumnLayout { Name=name, IsDefault=true, Columns=_selected.Select((x,i)=>x with { DisplayIndex=i }).ToList() };
        try { using var response=await _api.PutAsJsonAsync("api/columns/layouts",layout); response.EnsureSuccessStatusCode(); Close(); }
        catch(Exception ex) { StatusText.Text="Could not save layout: "+ex.Message; }
    }
    private void OnCancelClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e) => Close();
    private void Reindex() { for(var i=0;i<_selected.Count;i++) _selected[i]=_selected[i] with { DisplayIndex=i }; }
}