# Stage 1: Build React frontend (same-origin API_URL = '')
FROM node:22-alpine AS frontend
WORKDIR /src/chatApp
COPY chatApp/package.json chatApp/package-lock.json ./
RUN npm ci
COPY chatApp/ ./
RUN npm run build

# Stage 2: Build .NET 10 backend
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY chatAppApi/chatAppApi/chatAppApi.csproj chatAppApi/chatAppApi/
RUN dotnet restore chatAppApi/chatAppApi/chatAppApi.csproj
COPY chatAppApi/ chatAppApi/
RUN dotnet publish chatAppApi/chatAppApi/chatAppApi.csproj -c Release -o /app/publish --no-restore

# Stage 3: Runtime image (ASP.NET Core serves API + SignalR + built React SPA)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=backend /app/publish ./
COPY --from=frontend /src/chatApp/dist ./wwwroot/

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "chatAppApi.dll"]
