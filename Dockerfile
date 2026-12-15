FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY . .
RUN dotnet restore src/ISwaps.API/ISwaps.API.csproj
RUN dotnet publish src/ISwaps.API/ISwaps.API.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish

RUN dotnet tool install dotnet-ef --tool-path /tools --version 8.* \
    && /tools/dotnet-ef migrations bundle \
       --project src/ISwaps.Infrastructure/ISwaps.Infrastructure.csproj \
       --startup-project src/ISwaps.API/ISwaps.API.csproj \
       --configuration Release \
       --output /app/publish/iswaps-migrations \
       --self-contained false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://0.0.0.0:10000
EXPOSE 10000

ENTRYPOINT ["dotnet", "ISwaps.API.dll"]
