using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Azure.Core.Serialization;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace IPInfo.Tests
{
    public class GetIPTests
    {
        // Loopback addresses keep the reverse DNS lookup off the network.
        [Theory]
        [InlineData("127.0.0.1")]
        [InlineData("127.0.0.1:50000")]
        [InlineData("127.0.0.1, 10.0.0.1")]
        [InlineData("127.0.0.1:50000, 10.0.0.1:443")]
        public async Task ReturnsFirstForwardedAddressWithoutPort(string forwardedFor)
        {
            var result = await InvokeAsync(forwardedFor);

            Assert.Equal("127.0.0.1", result.IPAddress);
            Assert.False(string.IsNullOrEmpty(result.IPAddressHostName));
            Assert.NotEqual("Issue resolving PTR", result.IPAddressHostName);
        }

        [Fact]
        public async Task ReportsPtrIssueWhenHeaderIsMissing()
        {
            var result = await InvokeAsync(forwardedFor: null);

            Assert.Null(result.IPAddress);
            Assert.Equal("Issue resolving PTR", result.IPAddressHostName);
        }

        private static async Task<IPResponse> InvokeAsync(string forwardedFor)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.Configure<WorkerOptions>(o => o.Serializer = new JsonObjectSerializer());
            using var provider = services.BuildServiceProvider();

            var context = new Mock<FunctionContext>();
            context.SetupGet(c => c.InstanceServices).Returns(provider);

            var request = new FakeRequest(context.Object);
            if (forwardedFor != null)
            {
                request.Headers.Add("X-Forwarded-For", forwardedFor);
            }

            var response = await GetIP.Run(request, context.Object);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            response.Body.Position = 0;
            return await JsonSerializer.DeserializeAsync<IPResponse>(response.Body);
        }

        private sealed class FakeRequest : HttpRequestData
        {
            public FakeRequest(FunctionContext context) : base(context) { }

            public override Stream Body { get; } = new MemoryStream();
            public override HttpHeadersCollection Headers { get; } = new();
            public override IReadOnlyCollection<IHttpCookie> Cookies { get; } = Array.Empty<IHttpCookie>();
            public override Uri Url { get; } = new("http://localhost/api/GetIP");
            public override IEnumerable<ClaimsIdentity> Identities { get; } = Array.Empty<ClaimsIdentity>();
            public override string Method => "GET";

            public override HttpResponseData CreateResponse() => new FakeResponse(FunctionContext);
        }

        private sealed class FakeResponse : HttpResponseData
        {
            public FakeResponse(FunctionContext context) : base(context) { }

            public override HttpStatusCode StatusCode { get; set; }
            public override HttpHeadersCollection Headers { get; set; } = new();
            public override Stream Body { get; set; } = new MemoryStream();
            public override HttpCookies Cookies => null;
        }
    }
}
