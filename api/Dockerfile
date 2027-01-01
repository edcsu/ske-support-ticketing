FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/SupportDesk.Web -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# PDF exports need fonts, and the base image has none.
RUN apt-get update && apt-get install -y --no-install-recommends fontconfig fonts-dejavu-core && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /out .
# Sign-in keys live here. Keep it on a volume, or everyone is signed out on a restart.
RUN mkdir /keys && chown $APP_UID /keys
ENV DataProtection__Folder=/keys
VOLUME /keys
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "SupportDesk.Web.dll"]
