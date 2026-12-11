using System.Text;
using Router.Core.Connection;
using Router.Core.Protocol;
using Router.Core.Settings;
using Router.Core.Tests.Fakes;
using Router.Windows;

namespace Router.App.Tests;

/// <summary>
/// The real window on a real Windows desktop: a question from the gateway must be laid out
/// once, inside the window, and the window must keep answering. Version 0.2.0 froze on the
/// gateway binding question and showed half-painted text instead.
/// </summary>
public class MainWindowLayoutTests
{
    private const string Fingerprint = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    public static TheoryData<string> Questions => new()
    {
        // As the engine sends it: one 64-character word.
        "vpn.corp.example (192.0.2.10)\nSHA-256 CA: " + Fingerprint,
        // A long unbroken line of any kind must not widen the window either.
        new string('x', 300),
    };

    [Theory]
    [MemberData(nameof(Questions))]
    public void A_gateway_question_is_shown_and_the_window_keeps_responding(string prompt)
    {
        RunInWindow(window =>
        {
            var machine = new ConnectionMachine(new MemoryLoginBook(), new MemoryPasswords());
            machine.Begin();
            Apply(machine, """{"stage":"gateway_dns_verified"}""");
            Apply(machine, "{\"request\":\"trust\",\"prompt\":" + System.Text.Json.JsonSerializer.Serialize(prompt) + "}");
            Assert.Equal(ConnectionPhase.AwaitingInput, machine.Snapshot.Phase);

            var width = window.Width;
            window.Render(machine.Snapshot);
            Pump();

            var question = Find<Label>(window, label => label.Text == "Подтвердите привязку к шлюзу");
            var confirm = Find<Button>(window, button => button.Text == "Подтвердить");
            AssertInside(window, question);
            AssertInside(window, confirm);
            Assert.Equal(width, window.Width);
            Assert.DoesNotContain(Fingerprint, Texts(window));
            Assert.Contains(StatusTexts.TrustNote, Texts(window));
        });
    }

    [Fact]
    public void Each_kind_of_question_fits_the_window()
    {
        RunInWindow(window =>
        {
            var width = window.Width;
            foreach (var request in new[]
            {
                """{"request":"username","prompt":"Логин","site":"vpn.corp.example","pin":"ab","realm":"otp"}""",
                """{"request":"secret","prompt":"password:","factor":"password"}""",
                """{"request":"secret","prompt":"password:","factor":"ambiguous_after_otp"}""",
                """{"request":"gateway_fingerprint","prompt":"Для vpn.corp.example нужен другой удостоверяющий центр. Введите SHA-256 сертификата CA шлюза из доверенного канала ИТ. Если его нет, отмените вход."}""",
            })
            {
                var machine = new ConnectionMachine(new MemoryLoginBook(), new MemoryPasswords());
                machine.Begin();
                Apply(machine, request);
                window.Render(machine.Snapshot);
                Pump();
                AssertInside(window, Find<Button>(window, button => button.Visible && button.Text is "Продолжить" or "Подтвердить" && Shown(button)));
                Assert.Equal(width, window.Width);
            }
        });
    }

    private static void RunInWindow(Action<MainWindow> test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var folder = Directory.CreateTempSubdirectory("cvr-window-");
            try
            {
                Application.EnableVisualStyles();
                var controller = new ConnectionController(new ConnectionServices(new FakeEngine(), new FakeOfficialClient(), new MemoryLoginBook(), new MemoryPasswords(), new CountingSound(), new FakeBrowser()));
                var sync = new CheckPointSync(new EngineScripts(new EngineLayout(folder.FullName)));
                using var window = new MainWindow(controller, new AppSettings(Path.Combine(folder.FullName, "settings.json")), sync, Path.Combine(folder.FullName, "work-sites.json"));
                window.Show();
                Pump();
                test(window);

                // Still answering: a posted call runs at once.
                var answered = false;
                window.BeginInvoke(() => answered = true);
                Pump();
                Assert.True(answered, "the window stopped processing messages");
            }
            catch (Exception error)
            {
                failure = error;
            }
            finally
            {
                folder.Delete(recursive: true);
            }
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "the window thread hung");
        if (failure is not null)
        {
            throw new Xunit.Sdk.XunitException(failure.ToString());
        }
    }

    private static void Apply(ConnectionMachine machine, string json) =>
        machine.Apply(EngineProtocol.Parse(Encoding.UTF8.GetBytes(json))!);

    /// <summary>Lets the window lay out and paint, as it would between two messages.</summary>
    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
        {
            Application.DoEvents();
            Thread.Sleep(15);
        }
    }

    private static T Find<T>(Control root, Func<T, bool> match)
        where T : Control =>
        All(root).OfType<T>().Where(Shown).Single(match);

    private static IEnumerable<Control> All(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    private static string Texts(Control root) =>
        string.Join("\n", All(root).Where(Shown).Select(control => control.Text));

    private static bool Shown(Control control)
    {
        for (var current = control; current is not null; current = current.Parent)
        {
            if (!current.Visible)
            {
                return false;
            }
        }

        return true;
    }

    private static void AssertInside(Form window, Control control)
    {
        var area = window.RectangleToScreen(window.ClientRectangle);
        var bounds = control.RectangleToScreen(control.ClientRectangle);
        Assert.True(area.Contains(bounds), $"«{control.Text}» at {bounds} is outside the window {area}");
    }
}
