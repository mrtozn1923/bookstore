import { Injectable } from '@angular/core';

export interface ReviewFeed {
  source: string;
  ratings: number[];
}

// stand-in for a partner API whose first answer is incomplete
@Injectable({ providedIn: 'root' })
export class ReviewFeedService {
  private readonly answers = [
    '{ "source": "partner" }',
    '{ "source": "partner", "ratings": [5, 4, 4] }'
  ];
  private calls = 0;

  latest(): ReviewFeed {
    const body = this.answers[Math.min(this.calls++, this.answers.length - 1)];
    return JSON.parse(body) as ReviewFeed;
  }
}
