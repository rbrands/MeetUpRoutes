using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using BlazorApp.Api.Repositories;
using BlazorApp.Api.Utils;
using BlazorApp.Shared;

namespace MeetUpPlanner.Functions
{
    public class GetLinkPreview
    {
        private readonly ILogger _logger;
        private ServerSettingsRepository _serverSettingsRepository;
        private LinkPreviewService _linkPreviewRepository;
        private CosmosDBRepository<UserContactInfo> _cosmosUserRepository;
        private TenantSettingsRepository _tenantSettingsRepository;


        public GetLinkPreview(ILogger<GetLinkPreview> logger, 
                              ServerSettingsRepository serverSettingsRepository,
                              TenantSettingsRepository tenantSettingsRepository,
                              CosmosDBRepository<UserContactInfo> cosmosUserRepository,
                              LinkPreviewService linkPreviewRepository)
        {
            _logger = logger;
            _serverSettingsRepository = serverSettingsRepository;
            _linkPreviewRepository = linkPreviewRepository;
            _tenantSettingsRepository = tenantSettingsRepository;
            _cosmosUserRepository = cosmosUserRepository;
        }


        [Function("GetLinkPreview")]
        public async Task<IActionResult> Run(
            [HttpTrigger(AuthorizationLevel.Function, "post", Route = "GetLinkPreview")] HttpRequest req)
        {
            _logger.LogInformation($"C# HTTP trigger function GetLinkPreview processed a request.");
            LinkPreview linkPreview = new LinkPreview();
            try
            {
                CallingContext callingContext = await CallingContext.CreateCallingContext(req, _tenantSettingsRepository, _serverSettingsRepository, _cosmosUserRepository);
                callingContext.AssertConfirmedAccess();

                string requestBody = await new StreamReader(req.Body).ReadToEndAsync();
                linkPreview = JsonConvert.DeserializeObject<LinkPreview>(requestBody);

                if (linkPreview?.Url == null)
                    throw new ArgumentException("A valid URL is required.");

                var preview = await _linkPreviewRepository.GetLinkDataAsync(linkPreview.Url, req.HttpContext.RequestAborted);
                linkPreview.Title = preview.Title;
                linkPreview.Description = preview.Description;
                linkPreview.ImageUrl = preview.ImageUrl;
                linkPreview.Url = preview.Url;
                linkPreview.CanoncialUrl = preview.CanoncialUrl;
                linkPreview.Success = true;
                linkPreview.Message = null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetLinkPreview failed.");
                linkPreview ??= new LinkPreview();
                linkPreview.Success = false;
                linkPreview.Message = ex.Message;
            }

            return new OkObjectResult(linkPreview);
        }
    }
}
