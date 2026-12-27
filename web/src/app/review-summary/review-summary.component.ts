import { Component, computed, input } from '@angular/core';
import { ReviewFeed } from './review-feed.service';

@Component({
  selector: 'app-review-summary',
  template: `<p class="review-summary">{{ average() }} / 5 from {{ feed().source }}</p>`
})
export class ReviewSummaryComponent {
  readonly feed = input.required<ReviewFeed>();

  protected readonly average = computed(() => {
    const { ratings } = this.feed();
    return (ratings.reduce((sum, r) => sum + r, 0) / ratings.length).toFixed(1);
  });
}
