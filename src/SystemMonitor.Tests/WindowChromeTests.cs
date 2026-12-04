using System.Drawing;
using SystemMonitor.UI;
using Xunit;

namespace SystemMonitor.Tests;

/// Безрамочное окно: зоны, за которые тянут край. Системный заголовок убран,
/// эту работу теперь делает WM_NCHITTEST.
public class WindowChromeTests
{
    private static readonly Rectangle Window = new(100, 100, 800, 600);   // 100..900 x 100..700

    private static int Hit(int x, int y) => WindowChrome.HitTest(Window, new Point(x, y));

    [Fact]
    public void CentreIsPlainClientArea()
    {
        Assert.Equal(WindowChrome.HTCLIENT, Hit(500, 400));
    }

    [Theory]
    [InlineData(102, 400, WindowChrome.HTLEFT)]
    [InlineData(898, 400, WindowChrome.HTRIGHT)]
    [InlineData(500, 102, WindowChrome.HTTOP)]
    [InlineData(500, 698, WindowChrome.HTBOTTOM)]
    public void EdgesResize(int x, int y, int expected)
    {
        Assert.Equal(expected, Hit(x, y));
    }

    [Theory]
    [InlineData(101, 101, WindowChrome.HTTOPLEFT)]
    [InlineData(899, 101, WindowChrome.HTTOPRIGHT)]
    [InlineData(101, 699, WindowChrome.HTBOTTOMLEFT)]
    [InlineData(899, 699, WindowChrome.HTBOTTOMRIGHT)]
    public void CornersWinOverEdges(int x, int y, int expected)
    {
        Assert.Equal(expected, Hit(x, y));
    }

    [Fact]
    public void JustInsideTheBorderIsAlreadyContent()
    {
        // граница ровно ResizeBorder: на ней ещё край, за ней уже содержимое
        Assert.Equal(WindowChrome.HTLEFT, Hit(100 + WindowChrome.ResizeBorder, 400));
        Assert.Equal(WindowChrome.HTCLIENT, Hit(100 + WindowChrome.ResizeBorder + 1, 400));
    }

    [Fact]
    public void WholeWindowIsClaimedOnlyForNcCalcSizeWithParams()
    {
        // wParam=TRUE — отвечаем сами, и клиентской областью становится всё окно:
        // иначе система оставляет себе рамку и красит верхнюю полосу цветом заголовка
        Assert.True(WindowChrome.ClaimsWholeWindow(WindowChrome.WM_NCCALCSIZE, new IntPtr(1)));

        // wParam=FALSE — в lParam простой RECT, это работа DefWindowProc
        Assert.False(WindowChrome.ClaimsWholeWindow(WindowChrome.WM_NCCALCSIZE, IntPtr.Zero));

        // чужие сообщения не трогаем
        Assert.False(WindowChrome.ClaimsWholeWindow(WindowChrome.WM_NCHITTEST, new IntPtr(1)));
        Assert.False(WindowChrome.ClaimsWholeWindow(WindowChrome.WM_GETMINMAXINFO, new IntPtr(1)));
    }

    [Fact]
    public void InputLanguageMessagesBypassWinForms()
    {
        // сборка идёт с InvariantGlobalization: событие смены раскладки у WinForms
        // просит CultureInfo по LCID (1049 для ru-RU) и роняет приложение,
        // поэтому оба сообщения уходят мимо него — прямо DefWindowProc
        Assert.True(WindowChrome.IsInputLanguageMessage(WindowChrome.WM_INPUTLANGCHANGE));
        Assert.True(WindowChrome.IsInputLanguageMessage(WindowChrome.WM_INPUTLANGCHANGEREQUEST));

        Assert.False(WindowChrome.IsInputLanguageMessage(WindowChrome.WM_NCHITTEST));
        Assert.False(WindowChrome.IsInputLanguageMessage(WindowChrome.WM_NCLBUTTONDOWN));
    }

    [Fact]
    public void NarrowBorderCanBeRequested()
    {
        Assert.Equal(WindowChrome.HTCLIENT, WindowChrome.HitTest(Window, new Point(103, 400), border: 2));
        Assert.Equal(WindowChrome.HTLEFT, WindowChrome.HitTest(Window, new Point(101, 400), border: 2));
    }
}
