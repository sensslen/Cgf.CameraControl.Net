using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cgf.CameraControl.App.Editing;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Views;

namespace Cgf.CameraControl.App.Tests;

[Collection("Avalonia UI")]
public class FunctionEditorViewTests
{
    [Fact]
    public async Task FunctionParametersAndKeyboardBindingsAppearInEditor()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(FunctionEditorViewTests).Assembly);
        await session.Dispatch(() =>
        {
            var entry = new NewEntry(new Localizer(), EntryKind.Interface, 1) { SelectedType = "keyboard" }.Entry;
            var functions = entry.Fields.OfType<FunctionsField>().Single();
            functions.AddRowCommand.Execute(null);
            var function = Assert.Single(functions.Rows);
            var bindings = entry.Fields.OfType<KeyboardFunctionsField>().Single();
            bindings.AddRowCommand.Execute(null);
            var editor = new EntryEditorView { DataContext = entry };
            var window = new Window { Width = 700, Height = 3000, Content = editor };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(editor.GetVisualDescendants().OfType<ComboBox>(),
                    control => control.DataContext == function.Fields.OfType<ChoiceField>().Single());
                Assert.Contains(editor.GetVisualDescendants().OfType<TextBox>(),
                    control => control.DataContext == function.Fields.OfType<NumberField>().Single());
                Assert.Equal(2, editor.GetVisualDescendants().OfType<TextBox>()
                    .Count(control => control.DataContext == bindings.Rows[0]));
            }
            finally
            {
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }
}
