import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { OAuthClient, StocksService } from '../services/stocks.service';

@Component({
    selector: 'app-oauth-consent',
    templateUrl: './oauth-consent.component.html',
    changeDetection: ChangeDetectionStrategy.Eager
})
export class OAuthConsentComponent implements OnInit {
    private stockService = inject(StocksService);
    private route = inject(ActivatedRoute);

    client: OAuthClient | null = null
    failed = false
    inProgress = false

    ngOnInit() {
        this.stockService.getOAuthClient(this.parameter('client_id'), this.parameter('redirect_uri')).subscribe({
            next: client => this.client = client,
            error: () => this.failed = true
        })
    }

    submit(approved: boolean) {
        this.inProgress = true

        this.stockService.submitOAuthConsent({
            clientId: this.parameter('client_id'),
            redirectUri: this.parameter('redirect_uri'),
            codeChallenge: this.parameter('code_challenge'),
            codeChallengeMethod: this.parameter('code_challenge_method'),
            state: this.parameter('state'),
            approved: approved
        }).subscribe({
            // only ever go to the url that the server validated
            next: response => window.location.href = response.redirectUrl,
            error: () => {
                this.inProgress = false
                this.failed = true
            }
        })
    }

    private parameter(name: string): string {
        return this.route.snapshot.queryParamMap.get(name) ?? ''
    }
}
