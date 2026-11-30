import { Component, EventEmitter, Input, Output, ChangeDetectionStrategy } from '@angular/core';
import { BrokerageAccount, StockPosition, StockQuote} from '../../services/stocks.service';
import {CurrencyPipe, DecimalPipe, NgClass, PercentPipe} from "@angular/common";
import {toggleVisuallyHidden} from "../../services/utils";
import { StockTradingPositionComponent } from "./stock-trading-position.component";
import { StockLinkAndTradingviewLinkComponent } from "src/app/shared/stocks/stock-link-and-tradingview-link.component";
import { TimeAgoPipe } from '../../services/time-ago.pipe';
import { ParsedDatePipe } from '../../services/parsedDate.filter';


@Component({
    selector: 'app-stock-trading-positions',
    templateUrl: './stock-trading-positions.component.html',
    styleUrls: ['./stock-trading-positions.component.css'],
    changeDetection: ChangeDetectionStrategy.Eager,
    imports: [StockTradingPositionComponent, CurrencyPipe, PercentPipe, StockLinkAndTradingviewLinkComponent, NgClass, TimeAgoPipe, ParsedDatePipe, DecimalPipe]
})
export class StockTradingPositionsComponent {
    
    @Input()
    set positions(value: StockPosition[]) {
        this._positions = value;
        this.applySorting();
    }
    get positions(): StockPosition[] {
        return this._positions;
    }
    private _positions: StockPosition[] = [];
    
    @Input()
    brokerageAccount: BrokerageAccount | null = null;
    @Input()
    quotes: Record<string, StockQuote> | null = null;
    
    @Output()
    positionChanged = new EventEmitter()

    private _visibleDetails: Set<string> = new Set<string>();
    sortColumn: string = 'cost';
    sortDirection: 'asc' | 'desc' = 'desc';

    toggleVisibility(elem: HTMLElement) {
        toggleVisuallyHidden(elem)
    }

    getQuote(p: StockPosition) {
        if (this.quotes) {
            return this.quotes[p.ticker]
        }
        return null
    }

    getPrice(p: StockPosition) {
        return this.getQuote(p)?.price || 0
    }

    getUnrealizedGainLoss(p: StockPosition) {
        const quote = this.getQuote(p);
        if (quote) {
            return (quote.price - p.averageCostPerShare) * p.numberOfShares;
        }
        return 0;
    }

    getPercentGainLoss(p: StockPosition) {
        const quote = this.getQuote(p);
        if (quote) {
            const gain = (quote.price - p.averageCostPerShare) / p.averageCostPerShare;
            return p.isShort ? -gain : gain;
        }
        return 0;
    }

    getMarketValue(p: StockPosition) {
        const quote = this.getQuote(p);
        if (quote) {
            return quote.price * p.numberOfShares;
        }
        return 0;
    }

    getTotalMarketValue() {
        return this._positions.reduce((total, p) => total + this.getMarketValue(p), 0);
    }

    getPercentOfAccount(p: StockPosition) {
        const totalValue = this.getTotalMarketValue();
        if (totalValue === 0) {
            return 0;
        }
        return this.getMarketValue(p) / totalValue;
    }

    getTotalCost() {
        return this._positions.reduce((total, p) => total + p.cost, 0);
    }

    getPercentOfTotalCost(p: StockPosition) {
        const totalCost = this.getTotalCost();
        if (totalCost === 0) {
            return 0;
        }
        return p.cost / totalCost;
    }

    // p.profit is realized profit, including dividends and fees
    getTotalReturn(p: StockPosition) {
        return p.profit + this.getUnrealizedGainLoss(p);
    }

    getTotalReturnPercent(p: StockPosition) {
        if (p.totalAcquiredCost === 0) {
            return 0;
        }
        return this.getTotalReturn(p) / p.totalAcquiredCost;
    }

    getOrdersForPosition(ticker: string) {
        if (!this.brokerageAccount) {
            return [];
        }
        return this.brokerageAccount.stockOrders.filter(o => o.ticker === ticker);
    }

    toggleDetails(ticker: string) {
        if (this._visibleDetails.has(ticker)) {
            this._visibleDetails.delete(ticker);
        } else {
            this._visibleDetails.add(ticker);
        }
    }

    isDetailsVisible(ticker: string): boolean {
        return this._visibleDetails.has(ticker);
    }

    sortBy(column: string) {
        if (this.sortColumn === column) {
            // Toggle direction if clicking same column
            this.sortDirection = this.sortDirection === 'asc' ? 'desc' : 'asc';
        } else {
            // New column, default to descending
            this.sortColumn = column;
            this.sortDirection = 'desc';
        }

        this.applySorting();
    }

    private applySorting() {
        this._positions = [...this._positions].sort((a, b) => {
            let aValue: string | number;
            let bValue: string | number;

            switch (this.sortColumn) {
                case 'ticker':
                    aValue = a.ticker;
                    bValue = b.ticker;
                    break;
                case 'shares':
                    aValue = a.numberOfShares;
                    bValue = b.numberOfShares;
                    break;
                case 'price':
                    aValue = this.getPrice(a);
                    bValue = this.getPrice(b);
                    break;
                case 'avgCost':
                    aValue = a.averageCostPerShare;
                    bValue = b.averageCostPerShare;
                    break;
                case 'unrealizedGainLoss':
                    aValue = this.getUnrealizedGainLoss(a);
                    bValue = this.getUnrealizedGainLoss(b);
                    break;
                case 'cost':
                    aValue = a.cost;
                    bValue = b.cost;
                    break;
                case 'marketValue':
                    aValue = this.getMarketValue(a);
                    bValue = this.getMarketValue(b);
                    break;
                case 'totalReturn':
                    aValue = this.getTotalReturn(a);
                    bValue = this.getTotalReturn(b);
                    break;
                case 'daysHeld':
                    aValue = a.daysHeld;
                    bValue = b.daysHeld;
                    break;
                case 'lastTransaction':
                    aValue = new Date(a.lastTransaction).getTime();
                    bValue = new Date(b.lastTransaction).getTime();
                    break;
                case 'percentOfAccount':
                    aValue = this.getPercentOfAccount(a);
                    bValue = this.getPercentOfAccount(b);
                    break;
                case 'percentGainLoss':
                    aValue = this.getPercentGainLoss(a);
                    bValue = this.getPercentGainLoss(b);
                    break;
                default:
                    return 0;
            }

            if (typeof aValue === 'string' && typeof bValue === 'string') {
                const comparison = aValue.localeCompare(bValue);
                return this.sortDirection === 'asc' ? comparison : -comparison;
            } else {
                const comparison = ((aValue as number) || 0) - ((bValue as number) || 0);
                return this.sortDirection === 'asc' ? comparison : -comparison;
            }
        });
    }

    getSortIcon(column: string): string {
        if (this.sortColumn !== column) {
            return 'bi-chevron-expand';
        }
        return this.sortDirection === 'asc' ? 'bi-chevron-up' : 'bi-chevron-down';
    }
}

