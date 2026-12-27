using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BlazorApp.Client.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Api.Tests;

public class NotificationMessageTests
{
    [Fact]
    public async Task ErrorTextRendersUntrustedHtmlAsText()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            NotificationMessage notification = null;
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object>
            {
                [nameof(NotificationHost.Capture)] = (Action<NotificationMessage>)(value => notification = value)
            });
            var root = await renderer.RenderComponentAsync<NotificationHost>(parameters);

            notification.ShowErrorText("Fehler: <img src=x onerror=alert(1)>");
            var html = root.ToHtmlString();

            Assert.Contains("&lt;img", html);
            Assert.DoesNotContain("<img", html);

            notification.ShowError("<strong>Existing markup</strong>");
            Assert.Contains("<strong>Existing markup</strong>", root.ToHtmlString());
        });
    }

    public sealed class NotificationHost : ComponentBase
    {
        [Parameter]
        public Action<NotificationMessage> Capture { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<NotificationMessage>(0);
            builder.AddComponentReferenceCapture(1, instance => Capture((NotificationMessage)instance));
            builder.CloseComponent();
        }
    }
}
