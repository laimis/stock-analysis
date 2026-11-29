import {Component, Input, ChangeDetectionStrategy} from '@angular/core';
import {StockPosition} from "../../services/stocks.service";
import {stockPositionsExportLink} from "../../services/links.service";
import {GetStockStrategies} from "../../services/utils";
import { CurrencyPipe, DatePipe, DecimalPipe, NgClass, PercentPipe } from '@angular/common';
import { TradingViewLinkComponent } from "src/app/shared/stocks/trading-view-link.component";
import { StockLinkComponent } from "src/app/shared/stocks/stock-link.component";


@Component({
    selector: 'app-stock-trading-closed-positions',
    templateUrl: './stock-trading-closed-positions.component.html',
    styleUrls: ['./stock-trading-closed-positions.component.css'],
    imports: [DatePipe, PercentPipe, CurrencyPipe, DecimalPipe, NgClass, TradingViewLinkComponent, StockLinkComponent],
    changeDetection: ChangeDetectionStrategy.Eager,
    standalone: true
})
export class StockTradingClosedPositionsComponent {
    tickers: string[] = []
    groupedByMonth: {
        month: string,
        positions: StockPosition[],
        wins: StockPosition[],
        losses: StockPosition[]
    }[] = []
    strategies: string[] = []
    sortColumn: string = 'closed'
    sortDirection: number = -1
    tickerFilter: string = 'all'
    gradeFilter: string = 'all'
    outcomeFilter: string = 'all'
    plFilter: string = 'all'
    strategyFilter: string = 'all'
    showNotes: number = -1
    LAYOUT_OPTION_TABLE: string = 'table'
    LAYOUT_OPTION_SPLIT_OUTCOME: string = 'splitoutcome'
    layout: string = this.LAYOUT_OPTION_TABLE

    private _positions: StockPosition[] = []

    get positions(): StockPosition[] {
        return this._positions
    }

    @Input()
    set positions(value: StockPosition[]) {
        this._positions = value
        this.tickers = value
            .map(p => p.ticker)
            .filter((v, i, a) => a.indexOf(v) === i)
            .sort()
        const groupedByMonth = value.reduce((a, b) => {
            const key = b.closed.substring(0, 7)
            if (!a.has(key)) {
                a.set(key, [])
            }
            const arr = a.get(key)
            if (arr) {
                arr.push(b)
            }
            return a
        }, new Map<string, StockPosition[]>())

        const groupedByMonthArray : { month: string, positions: StockPosition[], wins: StockPosition[], losses: StockPosition[] }[] = []
        groupedByMonth.forEach((value, key) => {
            groupedByMonthArray.push(
                {
                    month: key,
                    positions: value,
                    wins: value.filter(p => p.profit >= 0),
                    losses: value.filter(p => p.profit < 0)
                }
            )
        })
        this.groupedByMonth = groupedByMonthArray

        value.map(
            (s) => {
                const strategyLabel = s.labels.findIndex(l => l.key === 'strategy')
                if (strategyLabel === -1) {
                    return null
                }
                return s.labels[strategyLabel].value
            }
        )
            .filter((v, i, a) => v !== null && a.indexOf(v) === i) // unique
            .filter(v => v !== null) // remove nulls
            .forEach(s => this.strategies.push(s))

        GetStockStrategies().forEach(
            s => {
                if (this.strategies.indexOf(s.key) === -1) {
                    this.strategies.push(s.key)
                }
            })

        this.strategies.sort()
    }

    getPositionsExportLink() {
        return stockPositionsExportLink()
    }

    matchesFilter(position: StockPosition) {

        if (this.tickerFilter != 'all' && !position.ticker.toLowerCase().includes(this.tickerFilter.toLowerCase())) {
            return false
        }

        if (this.gradeFilter != 'all' && position.grade != this.gradeFilter) {
            return false
        }

        if (this.strategyFilter != 'all' && !this.matchesStrategyCheck(position, this.strategyFilter)) {
            return false
        }

        if (this.plFilter != 'all') {
            const value = parseFloat(this.plFilter)
            if (value > 0) {
                return position.profit >= value
            } else {
                return position.profit < value
            }
        }

        const winMasmatch = position.profit >= 0 && this.outcomeFilter === 'loss'
        const lossMismatch = position.profit < 0 && this.outcomeFilter === 'win'

        return !(this.outcomeFilter != 'all' && (winMasmatch || lossMismatch));
    }

    toggleShowNotes(index: number) {
        if (this.showNotes == index) {
            this.showNotes = -1
        } else {
            this.showNotes = index
        }
    }

    filterByTickerChanged(value: string) {
        this.tickerFilter = value
    }

    filterByGradeChanged(value: string) {
        this.gradeFilter = value
    }

    filterByOutcomeChanged(value: string) {
        this.outcomeFilter = value
    }

    // ugly name, but essentially this returns a property for grouping
    // trades, and it's either closed date or open date of a position right now, otherwise, no grouping is

    filterByPLChanged(value: string) {
        this.plFilter = value
    }

    filterByStrategyChanged(value: string) {
        this.strategyFilter = value
    }

    matchesStrategyCheck(p: StockPosition, strategy: string) {
        return p.labels.findIndex(l => l.key === "strategy" && l.value === strategy) !== -1
    }

    // returned as we want no separator in that case (ie, if sorted by gain, grouping those by month makes no sense)
    getPropertyForSeperatorGrouping(position: StockPosition) {
        let groupingInput = ""
        if (this.sortColumn === 'opened') {
            groupingInput = position.opened
        }
        if (this.sortColumn === 'closed') {
            groupingInput = position.closed
        }

        if (groupingInput === "") {
            return ""
        }

        return groupingInput.substring(0, 7)
    }

    getPositionsForMonth(month: string) {
        return this.positions.filter(p => this.getPropertyForSeperatorGrouping(p) === month)
    }

    getRRSumForMonth(position: StockPosition) {
        const positions = this.getPositionsForMonth(this.getPropertyForSeperatorGrouping(position))
        return positions.reduce((a, b) => a + (b.rr ?? 0), 0)
    }

    getProfitSumForMonth(position: StockPosition) {
        const positions = this.getPositionsForMonth(this.getPropertyForSeperatorGrouping(position))
        return this.getProfitSum(positions)
    }

    getProfitSum(positions: StockPosition[]) {
        return positions.reduce((a, b) => a + b.profit, 0)
    }

    getTradeCountByGradeForMonth(position: StockPosition, grade: string) {
        const positions = this.getPositionsForMonth(this.getPropertyForSeperatorGrouping(position))
        return positions.filter(p => p.grade === grade).length
    }

    getTradeCountForMonth(position: StockPosition) {
        const positions = this.getPositionsForMonth(this.getPropertyForSeperatorGrouping(position))
        return positions.length
    }

    sort(column: string) {
        const func = this.getSortFunc(column);

        if (this.sortColumn != column) {
            this.sortDirection = -1
        } else {
            this.sortDirection *= -1
        }
        this.sortColumn = column

        const finalFunc = (a: StockPosition, b: StockPosition) => {
            if (!func) {
                return 0
            }
            
            const result = func(a, b)
            return result * this.sortDirection
        }

        this.positions.sort(finalFunc)
    }

    toggleLayout() {
        if (this.layout === this.LAYOUT_OPTION_TABLE) {
            this.layout = this.LAYOUT_OPTION_SPLIT_OUTCOME
        } else {
            this.layout = this.LAYOUT_OPTION_TABLE
        }
    }

    private getSortFunc(column: string) {
        switch (column) {
            case "daysHeld":
                return (a: StockPosition, b: StockPosition) => a.daysHeld - b.daysHeld
            case "opened":
                return (a: StockPosition, b: StockPosition) => a.opened.localeCompare(b.opened)
            case "closed":
                return (a: StockPosition, b: StockPosition) => a.closed.localeCompare(b.closed)
            case "rr":
                return (a: StockPosition, b: StockPosition) => (a.rr ?? 0) - (b.rr ?? 0)
            case "profit":
                return (a: StockPosition, b: StockPosition) => a.profit - b.profit
            case "gainPct":
                return (a: StockPosition, b: StockPosition) => (a.gainPct ?? 0) - (b.gainPct ?? 0)
            case "grade":
                return (a: StockPosition, b: StockPosition) => (a.grade ?? "").localeCompare((b.grade ?? ""))
            case "ticker":
                return (a: StockPosition, b: StockPosition) => a.ticker.localeCompare(b.ticker)
        }

        console.log("unrecognized sort column " + column)
        return null;
    }
}
