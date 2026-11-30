import {Component, EventEmitter, Input, Output, ChangeDetectionStrategy} from '@angular/core';
import {StockTradingPerformance, TradingStrategyPerformance} from '../../services/stocks.service';
import { CurrencyPipe, DecimalPipe, NgTemplateOutlet, PercentPipe } from '@angular/common';

type PerformanceKey = keyof StockTradingPerformance

interface StrategyColumn {
    key: PerformanceKey
    label: string
    title: string
    format: 'currency' | 'percent' | 'decimal' | 'integer'
    // color positive/negative values
    signed?: boolean
    // winners / losers breakdown shown under the value
    split?: [PerformanceKey, PerformanceKey]
}

@Component({
    selector: 'app-stock-trading-strategies',
    templateUrl: './stock-trading-strategies.component.html',
    styleUrls: ['./stock-trading-strategies.component.css'],
    imports: [DecimalPipe, CurrencyPipe, PercentPipe, NgTemplateOutlet],
    changeDetection: ChangeDetectionStrategy.Eager,
    standalone: true
})
export class StockTradingStrategiesComponent {

    readonly columnGroups: { label: string, columns: StrategyColumn[] }[] = [
        {
            label: 'Return', columns: [
                {key: 'profit', label: 'P/L', title: 'Total profit or loss across all trades', format: 'currency', signed: true},
                {key: 'riskAdjustedReturn', label: 'Risk Adj. Return', title: 'P/L divided by max cash', format: 'percent', signed: true},
                {key: 'avgReturnPct', label: 'Avg %', title: 'Average return per trade (winners / losers)', format: 'percent', signed: true, split: ['winAvgReturnPct', 'lossAvgReturnPct']},
                {key: 'ev', label: 'E/V', title: 'Expected value: average P/L to expect per trade', format: 'currency', signed: true},
            ]
        },
        {
            label: 'Risk', columns: [
                {key: 'maxCashNeeded', label: 'Max Cash', title: 'Most capital tied up in open trades at one time', format: 'currency'},
                {key: 'maxDrawdown', label: 'Max DD', title: 'Largest cumulative loss over a run of trades', format: 'currency'},
                {key: 'maxWinAmount', label: 'Max Win', title: 'Largest winning trade', format: 'currency'},
                {key: 'maxLossAmount', label: 'Max Loss', title: 'Largest losing trade', format: 'currency'},
            ]
        },
        {
            label: 'Ratios', columns: [
                {key: 'winPct', label: 'Win %', title: 'Share of trades that were profitable', format: 'percent'},
                {key: 'profitRatio', label: 'Profit', title: 'Average win $ divided by average loss $', format: 'decimal'},
                {key: 'returnPctRatio', label: 'Pct', title: 'Average win % divided by average loss %', format: 'decimal'},
                {key: 'rrRatio', label: 'R/R', title: 'Average risk/reward of winners divided by that of losers', format: 'decimal'},
                {key: 'rrSum', label: 'R/R Sum', title: 'Risk/reward added up across all trades', format: 'decimal', signed: true},
                {key: 'sharpeRatio', label: 'Sharpe', title: 'Average return divided by its standard deviation, per trade, not annualized', format: 'decimal'},
            ]
        },
        {
            label: 'Activity', columns: [
                {key: 'averageDaysHeld', label: 'Days Held', title: 'Average days held (winners / losers)', format: 'integer', split: ['winAvgDaysHeld', 'lossAvgDaysHeld']},
                {key: 'numberOfTrades', label: 'Trades', title: 'Number of trades', format: 'integer'},
            ]
        },
    ]

    sortedResults: TradingStrategyPerformance[] = []
    sortProperty = ''
    sortDirection = 1

    // strategy the others are measured against, optional
    @Input() baselineName: string = ''
    // strategy currently being compared, optional
    @Input() comparedName: string = ''
    // show an action to compare a strategy
    @Input() comparable: boolean = false
    @Output() compare = new EventEmitter<string>()

    @Input()
    set results(value: TradingStrategyPerformance[]) {
        // copy so that sorting does not reorder the caller's array
        this.sortedResults = [...(value ?? [])]
        this.doSort()
    }

    get baseline() {
        return this.sortedResults.find(r => r.strategyName === this.baselineName)
    }

    value(r: TradingStrategyPerformance, key: PerformanceKey) {
        return r.performance[key] as number
    }

    sort(propertyName: string) {
        if (this.sortProperty === propertyName) {
            this.sortDirection *= -1
        } else {
            // names read best from A to Z, numbers from the highest
            this.sortDirection = propertyName === 'strategyName' ? 1 : -1
        }

        this.sortProperty = propertyName
        this.doSort()
    }

    ariaSort(propertyName: string) {
        if (this.sortProperty !== propertyName) {
            return 'none'
        }
        return this.sortDirection === 1 ? 'ascending' : 'descending'
    }

    private doSort() {
        if (!this.sortProperty) {
            return
        }

        const sortValue = (r: TradingStrategyPerformance) => this.sortProperty === 'strategyName' ?
            r.strategyName : this.value(r, this.sortProperty as PerformanceKey)

        this.sortedResults.sort((a, b) => {
            const aVal = sortValue(a)
            const bVal = sortValue(b)
            if (aVal < bVal) {
                return -1 * this.sortDirection
            }
            if (aVal > bVal) {
                return this.sortDirection
            }
            return 0
        })
    }
}
