# Dockerfile for DCMS.Api
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["src/DCMS.Api/DCMS.Api.csproj", "src/DCMS.Api/"]
COPY ["src/DCMS.Infrastructure/DCMS.Infrastructure.csproj", "src/DCMS.Infrastructure/"]
COPY ["src/DCMS.Application/DCMS.Application.csproj", "src/DCMS.Application/"]
COPY ["src/DCMS.Domain/DCMS.Domain.csproj", "src/DCMS.Domain/"]
RUN dotnet restore "src/DCMS.Api/DCMS.Api.csproj"
COPY . .
WORKDIR "/src/src/DCMS.Api"
RUN dotnet build "DCMS.Api.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "DCMS.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "DCMS.Api.dll"]
