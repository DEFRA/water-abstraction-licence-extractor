FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY . ./

RUN dotnet restore WALE.Api/WALE.Api.csproj

RUN dotnet publish WALE.Api/WALE.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

COPY ./WALE.Api/nginx.conf /etc/nginx/conf.d/default.conf

WORKDIR /app
COPY --from=build /app/publish .

# Skia needs a system typeface for any font a PDF does not embed, and the base image ships none.
RUN apt-get update \
    && apt-get install -y --allow-unauthenticated \
        libleptonica-dev \
        fontconfig \
        fonts-liberation \
        fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/*

EXPOSE 8080

ENTRYPOINT ["dotnet", "WALE.Api.dll"]