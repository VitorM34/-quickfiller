FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json ./
COPY src/QuickFiller.Domain/QuickFiller.Domain.csproj src/QuickFiller.Domain/
COPY src/QuickFiller.Application/QuickFiller.Application.csproj src/QuickFiller.Application/
COPY src/QuickFiller.Infrastructure/QuickFiller.Infrastructure.csproj src/QuickFiller.Infrastructure/
COPY src/QuickFiller.Api/QuickFiller.Api.csproj src/QuickFiller.Api/

# Restora so o projeto Api (puxa Domain/Application/Infrastructure via ProjectReference) -
# evita depender da .sln inteira ou dos projetos de teste dentro da imagem de build.
RUN dotnet restore src/QuickFiller.Api/QuickFiller.Api.csproj

COPY src/ src/
RUN dotnet publish src/QuickFiller.Api/QuickFiller.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# poppler-utils (pdftoppm) + tesseract-ocr (+ dados de portugues) sao usados pelo fallback de
# OCR (OcrTimeCardExtractor) quando o cartao de ponto nao tem camada de texto real - ver
# PROCESSO.md. Sao os mesmos binarios usados em dev via `brew install poppler tesseract
# tesseract-lang`; aqui via apt porque a imagem base e Debian.
RUN apt-get update \
    && apt-get install -y --no-install-recommends poppler-utils tesseract-ocr tesseract-ocr-por \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "QuickFiller.Api.dll"]
