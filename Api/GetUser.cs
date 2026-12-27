using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using BlazorApp.Shared;
using BlazorApp.Api.Repositories;
using BlazorApp.Api.Utils;

namespace BlazorApp.Api
{
    public class GetUser
    {
        private readonly ILogger _logger;
        private readonly IConfiguration _config;
        private CosmosDBRepository<UserContactInfo> _cosmosRepository;

        public GetUser(ILogger<GetUser> logger,
                       IConfiguration config,
                       CosmosDBRepository<UserContactInfo> cosmosRepository
        )
        {
            _logger = logger;
            _config = config;
            _cosmosRepository = cosmosRepository;
        }

        [Function(nameof(GetUser))]
        public  async Task<IActionResult> Run(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "GetUser")] HttpRequest req)
        {
            ClientPrincipal clientPrincipal = Utils.UserDetails.GetClientPrincipal(req);
            _logger.LogInformation($"GetUser for user {clientPrincipal.UserDetails} with IdentityProvider {clientPrincipal.IdentityProvider}");
            string tenant = req.Headers[Constants.HEADER_TENANT];
            User user = new User();
            user.Principal = clientPrincipal;
            // Read UserDetails by assembling key
            if (user.IsAuthenticated)
            { 
                string key = tenant + "-" + clientPrincipal.GetUserKey();
                _logger.LogInformation($"GetUserDetails for user {key}");
                user.ContactInfo = await _cosmosRepository.GetItemByKey(key);
                if (null == user.ContactInfo)
                {
                    user.ContactInfo = new UserContactInfo();
                }
            }
            else
            {
                user.ContactInfo = new UserContactInfo();
            }

            return new OkObjectResult(user);
        }
    }
}