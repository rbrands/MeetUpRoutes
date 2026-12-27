using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using BlazorApp.Api.Utils;

namespace BlazorApp.Api
{
    public static class GetVersion
    {
        const string functionsVersion = Constants.VERSION;

        [Function("GetVersion")]
        public static async Task<IActionResult> Run(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = null)] HttpRequest req,
            FunctionContext context)
        {
            ILogger log = context.GetLogger("GetVersion");
            log.LogInformation("C# HTTP trigger function processed a request.");

            string name = req.Query["name"];

            string requestBody = await new StreamReader(req.Body).ReadToEndAsync();
            string responseMessage = functionsVersion;

            return new OkObjectResult(responseMessage);
        }
    }
}
