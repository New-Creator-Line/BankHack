FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /app

COPY src/TeaMate.Core/TeaMate.Core.csproj src/TeaMate.Core/
COPY src/TeaMate.AiGateway.Api/TeaMate.AiGateway.Api.csproj src/TeaMate.AiGateway.Api/
RUN --mount=type=cache,id=bankhack-nuget,target=/root/.nuget/packages dotnet restore src/TeaMate.AiGateway.Api/TeaMate.AiGateway.Api.csproj

COPY src/TeaMate.Core/ src/TeaMate.Core/
COPY src/TeaMate.AiGateway.Api/ src/TeaMate.AiGateway.Api/
RUN --mount=type=cache,id=bankhack-nuget,target=/root/.nuget/packages dotnet publish src/TeaMate.AiGateway.Api/TeaMate.AiGateway.Api.csproj -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=build /out .
EXPOSE 8080
ENTRYPOINT ["dotnet", "TeaMate.AiGateway.Api.dll"]
