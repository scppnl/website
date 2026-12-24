import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from '../icon/icon';
import { Pager } from './pager';

/**
 * "1 van 4 openstaand" with a link to the item before and after the open one. An arrow at an end of the list is shown
 * disabled. The links replace the address, so Back still returns to the list.
 */
@Component({
  selector: 'app-item-pager',
  imports: [RouterLink, Icon],
  styleUrl: './item-pager.scss',
  template: `
    <nav class="pager" [attr.aria-label]="label()">
      <span class="pager__position">{{ pager().position }}</span>
      @if (pager().previous; as link) {
        <a
          class="pager__arrow pager__previous"
          [routerLink]="link"
          replaceUrl
          [state]="{ fromList: fromList() }"
          [attr.aria-label]="previousLabel()"
        >
          <app-icon name="chevron-left" [size]="20" [strokeWidth]="2.2" />
        </a>
      } @else {
        <span
          class="pager__arrow pager__arrow--off pager__previous"
          role="link"
          aria-disabled="true"
          [attr.aria-label]="previousLabel()"
        >
          <app-icon name="chevron-left" [size]="20" [strokeWidth]="2.2" />
        </span>
      }
      @if (pager().next; as link) {
        <a
          class="pager__arrow pager__next"
          [routerLink]="link"
          replaceUrl
          [state]="{ fromList: fromList() }"
          [attr.aria-label]="nextLabel()"
        >
          <app-icon name="chevron-right" [size]="20" [strokeWidth]="2.2" />
        </a>
      } @else {
        <span
          class="pager__arrow pager__arrow--off pager__next"
          role="link"
          aria-disabled="true"
          [attr.aria-label]="nextLabel()"
        >
          <app-icon name="chevron-right" [size]="20" [strokeWidth]="2.2" />
        </span>
      }
    </nav>
  `,
})
export class ItemPager {
  readonly pager = input.required<Pager>();
  /** The name of the navigation. */
  readonly label = input.required<string>();
  readonly previousLabel = input.required<string>();
  readonly nextLabel = input.required<string>();
  /** Whether this entry was opened from the list, which the next item inherits. */
  readonly fromList = input(false);
}
