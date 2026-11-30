# Project for tracking stock and option buys and sells

The site allows to track stock and option purchases. Storage is managed using PostgreSQL.

Stock information is fetched using IEX API (https://iexcloud.io/docs/api/). You will need your own key when running the project.
# Current Build and Release status

![Build and test](https://github.com/laimis/stock-analysis/workflows/Build%20and%20test/badge.svg)

![Create Release](https://github.com/laimis/stock-analysis/workflows/Create%20Release/badge.svg)

# Implementation

## Frontend

Angular + ASP.NET Core. Nothing fancy, just basic screens to list your portfolio, search for stocks and provide their analysis.

## Backend

ASP.NET core, background tasks for stock price monitoring and 30 day sell reminders (avoid wash rule).

## Storage

Uses PostgreSQL for storing all information including event sourced aggregates.

## Deployments

Use Dockerfile to build a docker image that can then be run locally, on AWS, DigitalOcean, etc.

## Stock information

Stock information is provided by https://www.iexcloud.io/.
