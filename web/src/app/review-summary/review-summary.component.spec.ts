import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ReviewFeed } from './review-feed.service';
import { ReviewSummaryComponent } from './review-summary.component';

const complete: ReviewFeed = { source: 'partner', ratings: [5, 4, 4] };
const incomplete = { source: 'partner' } as ReviewFeed;

@Component({
  imports: [ReviewSummaryComponent],
  template: `
    @boundary {
      <app-review-summary [feed]="feed()" />
    } @error {
      <button (click)="feed.set(complete); $reset()">Try again</button>
    }
  `
})
class HostComponent {
  protected readonly complete = complete;
  readonly feed = signal(incomplete);
}

describe('ReviewSummaryComponent', () => {
  it('shows the average rating', () => {
    const fixture = TestBed.createComponent(ReviewSummaryComponent);
    fixture.componentRef.setInput('feed', complete);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('4.3 / 5 from partner');
  });

  it('is replaced by the error block until the boundary is reset', () => {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('app-review-summary')).toBeNull();

    fixture.nativeElement.querySelector('button').click();
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('4.3 / 5 from partner');
  });
});
