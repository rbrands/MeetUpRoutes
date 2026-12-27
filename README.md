# MeetUpRoutes 

Starting from [template](https://github.com/staticwebdev/blazor-starter/generate) for an [Blazor WebAssembly](https://docs.microsoft.com/aspnet/core/blazor/?view=aspnetcore-3.1#blazor-webassembly) client application, a C# [Azure Functions](https://docs.microsoft.com/azure/azure-functions/functions-overview) and a C# class library with shared code.
The application is intended to be used together with MeetUpPlanner for gathering routes for roadbiking and gravel-biking.

![MeetUpRoutes Archtecture](https://am3pap005files.storage.live.com/y4mRWnYoeqg9tVlCmLsjLwH654D50fovFBPCZJcAVQetscLfw3XKjoGM3df06lZFcZ6hz4ovZg0itfZYFTFHt4Zvf6UY0xmK6NvQTZkNX1DKaPhXhMktMYgsD8dS8h-Kk7eMvuipeEY1BCpBNPNeLh5HeaxWx7ei8JRjyur3a8ILhrzuLTL9Th8rtdlttm9fvli?width=1355&height=911&cropmode=none)

## Getting Started

Create a repository from the [GitHub template](https://docs.github.com/en/enterprise/2.22/user/github/creating-cloning-and-archiving-repositories/creating-a-repository-from-a-template) and then clone it locally to your machine.

Once you clone the project, open the solution in [Visual Studio Code](https://code.visualstudio.com/) and follow these steps:

- Install the .NET 10 SDK and Azure Functions Core Tools v4.
- In the **API** folder, copy `local.settings.example.json` to `local.settings.json` and configure the Cosmos DB settings.
- Start Azurite for the example's `AzureWebJobsStorage`, or configure an Azure Storage connection.
- Press **F5** to launch both the client application and the Functions API app

_Note: If you're using the Azure Functions CLI tools, refer to [the documentation](https://docs.microsoft.com/azure/azure-functions/functions-run-local?tabs=windows%2Ccsharp%2Cbash) on how to enable CORS._

## Template Structure

- **Client**: The Blazor WebAssembly sample application
- **API**: A C# Azure Functions API, which the Blazor application will call
- **Shared**: A C# class library with a shared data model between the Blazor and Functions application

## Deploy to Azure Static Web Apps

This application can be deployed to [Azure Static Web Apps](https://docs.microsoft.com/azure/static-web-apps), to learn how, check out [our quickstart guide](https://aka.ms/blazor-swa/quickstart).
The managed API uses the .NET 10 isolated worker runtime. The workflow publishes both projects before deployment. When running the API outside Static Web Apps, set `FUNCTIONS_WORKER_RUNTIME` to `dotnet-isolated`.

## Authentication and authorization

Authentication and authorization can easily be implemented as described in https://docs.microsoft.com/en-us/azure/static-web-apps/authentication-authorization. But to get the authentication/authorization tools provided with Blazor working an AuthenticationStateProvider is needed. An example - it's really easy - is provided by Anthony Chu, see https://anthonychu.ca/post/blazor-auth-azure-static-web-apps/ and on GitHub https://github.com/anthonychu/blazor-auth-static-web-apps. The AuthenticationStateProvider is used in this example to get the ClientPrincipal converted to a standard ClaimsPrincipal. AuthorizeView etc are working with this implementation. On server side see function GetUserDetails how the user identity can be leveraged.
