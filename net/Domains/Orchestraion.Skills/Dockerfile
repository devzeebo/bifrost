FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY net/Domains/Orchestraion.Skills.Contracts net/Domains/Orchestraion.Skills.Contracts
COPY net/Infrastructure/Orchestraion.Ai net/Infrastructure/Orchestraion.Ai
COPY net/Infrastructure/Orchestraion.Configuration net/Infrastructure/Orchestraion.Configuration
COPY net/Infrastructure/Orchestraion.Rpc.Abstractions net/Infrastructure/Orchestraion.Rpc.Abstractions
COPY net/Infrastructure/Orchestraion.Rpc.Generators net/Infrastructure/Orchestraion.Rpc.Generators
COPY net/Infrastructure/Orchestraion.Rpc net/Infrastructure/Orchestraion.Rpc
COPY net/Infrastructure/Orchestraion.MessageBus.Abstractions net/Infrastructure/Orchestraion.MessageBus.Abstractions
COPY net/Domains/Orchestraion.Skills net/Domains/Orchestraion.Skills
RUN dotnet publish net/Domains/Orchestraion.Skills/Orchestraion.Skills.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Orchestraion.Skills.dll"]
