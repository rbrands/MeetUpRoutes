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
using System.Collections.Generic;
using System.Linq;


namespace BlazorApp.Api
{
    public class GetUsers
    {
        private readonly ILogger _logger;
        private readonly IConfiguration _config;
        private CosmosDBRepository<UserContactInfo> _cosmosRepository;
        private readonly CosmosDBRepository<Route> _routeRepository;
        private TenantSettingsRepository _tenantRepository;
        private ServerSettingsRepository _serverSettingsRepository;

        public GetUsers(ILogger<GetUsers> logger,
                        IConfiguration config,
                        ServerSettingsRepository serverSettingsRepository,
                        TenantSettingsRepository tenantRepository,
                        CosmosDBRepository<UserContactInfo> cosmosRepository,
                        CosmosDBRepository<Route> routeRepository
        )
        {
            _logger = logger;
            _config = config;
            _serverSettingsRepository = serverSettingsRepository;
            _cosmosRepository = cosmosRepository;
            _routeRepository = routeRepository;
            _tenantRepository = tenantRepository;
        }

        [Function(nameof(GetUsers))]
        public async Task<IActionResult> Run(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "GetUsers")] HttpRequest req)
        {
            try
            {
                CallingContext callingContext = await CallingContext.CreateCallingContext(req, _tenantRepository, _serverSettingsRepository, _cosmosRepository);
                callingContext.AssertTenantAdminAccess();

                string tenant = callingContext.TenantSettings.TrackKey;
                var userInfos = await _cosmosRepository.GetItems(u => u.Tenant == tenant);
                if (!bool.TryParse(req.Query["includeRouteCounts"], out bool includeRouteCounts) || !includeRouteCounts)
                {
                    return new OkObjectResult(userInfos);
                }

                var authorIds = await _routeRepository.QueryItems(routes => RouteAuthorIds(routes, tenant));
                return new OkObjectResult(WithRouteCounts(userInfos, authorIds));
            }
            catch (Exception ex)
            {
                return new BadRequestErrorMessageResult(ex.Message);
            }
        }

        internal static IQueryable<string> RouteAuthorIds(IQueryable<Route> routes, string tenant)
        {
            return routes.Where(route => route.Tenant == tenant).Select(route => route.AuthorId);
        }

        internal static IEnumerable<MemberSummary> WithRouteCounts(
            IEnumerable<UserContactInfo> users, IEnumerable<string> authorIds)
        {
            var counts = authorIds.Where(id => !string.IsNullOrEmpty(id))
                                  .CountBy(id => id)
                                  .ToDictionary();
            return users.Select(user => new MemberSummary(user, counts.GetValueOrDefault(user.Id)));
        }
    }
}
