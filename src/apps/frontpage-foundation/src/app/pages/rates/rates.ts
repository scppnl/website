import { NgTemplateOutlet } from '@angular/common';
import { Component, signal } from '@angular/core';
import { commercialRate, formatEuro, ratesPage, rentalOptions } from '../../content/site-content';
import { CopyText } from '../../shared/copy/copy';
import { CtaBanner } from '../../shared/cta-banner/cta-banner';
import { Icon } from '../../shared/icon/icon';
import { PageHeader } from '../../shared/page-header/page-header';
import { Photo } from '../../shared/photo/photo';

@Component({
  selector: 'app-rates',
  imports: [PageHeader, Photo, CtaBanner, Icon, CopyText, NgTemplateOutlet],
  styleUrl: './rates.scss',
  templateUrl: './rates.html',
})
export class Rates {
  protected readonly content = ratesPage;
  protected readonly announcement = signal('');
  protected readonly options = rentalOptions.map((option) => ({
    ...option,
    standard: formatEuro(option.amount),
    business: formatEuro(commercialRate(option.amount)),
  }));

  protected announce(tariff: keyof typeof ratesPage.tariffs): void {
    const prices = this.options.map((option) => `${option.label} ${option[tariff]}`);
    this.announcement.set(`${this.content.tariffs[tariff]} geselecteerd. ${prices.join('. ')}.`);
  }
}
