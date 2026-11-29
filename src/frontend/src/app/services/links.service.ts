import {StockList} from "./stocks.service"

export function stockLists_getAnalysisLink(list: StockList) {
    const paramList = list.tickers.map(t => t.ticker).join(',')
    return `/reports/outcomes?tickers=${paramList}&title=${list.name}`
}

export function stockLists_getExportLink(list: StockList, justTickers: boolean = true) {
    let url = `/api/stocks/lists/${list.id}/export`

    if (justTickers) {
        url += '?justTickers=true'
    }

    return url
}

export function charts_getTradingViewLink(ticker: string) {
    return `https://www.tradingview.com/chart/kQn4rgoA/?symbol=${ticker}`
}

export function stockPendingPositionExportLink() {
    return '/api/stocks/pendingpositions/export'
}

export function stockPositionsExportLink() {
    return '/api/portfolio/stockpositions/export'
}

export function optionTransactionsExportLink() {
    return '/api/options/export'
}

export function optionClosedPositionExportLink() {
    return '/api/options/export/closed'
}
