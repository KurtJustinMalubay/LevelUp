FROM node:22-alpine AS css-build
WORKDIR /src
COPY package.json package-lock.json ./
RUN npm ci
COPY input.css ./
COPY Components ./Components
RUN mkdir -p wwwroot/css && npm run css:build

FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /src
COPY LevelUp.csproj ./
RUN dotnet restore LevelUp.csproj
COPY . ./
COPY --from=css-build /src/wwwroot/css/app.css ./wwwroot/css/app.css
RUN dotnet publish LevelUp.csproj --configuration Release --output /app/publish --no-restore \
    && framework_assets="$(dotnet msbuild LevelUp.csproj -getProperty:BlazorFrameworkStaticWebAssetRoot)" \
    && printf 'Blazor framework asset root: %s\n' "$framework_assets" \
    && dotnet nuget locals global-packages --list \
    && (find /usr/share/dotnet /root /home /tmp -type f -name blazor.web.js -print 2>/dev/null || true) \
    && test -s "$framework_assets/blazor.web.js" \
    && mkdir -p /app/publish/wwwroot/_framework \
    && cp -a "$framework_assets/." /app/publish/wwwroot/_framework/ \
    && test -s /app/publish/wwwroot/_framework/blazor.web.js

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15 AS final
WORKDIR /app
COPY --from=build /app/publish .
RUN test -s /app/wwwroot/_framework/blazor.web.js
ENV ASPNETCORE_HTTP_PORTS=10000
EXPOSE 10000
ENTRYPOINT ["dotnet", "LevelUp.dll"]
