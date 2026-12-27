import { Component, Input, ViewChild, computed, effect, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Book } from '../book';
import { QuantityPickerComponent } from '../quantity-picker/quantity-picker.component';
import { PriceTagComponent } from '../price-tag/price-tag.component';
import { FormsModule } from '@angular/forms';
import { NgOptimizedImage } from '@angular/common';
import { ReviewFeedService } from '../review-summary/review-feed.service';
import { ReviewSummaryComponent } from '../review-summary/review-summary.component';

@Component({
    selector: 'app-book-detail',
    templateUrl: './book-detail.component.html',
    styleUrls: ['./book-detail.component.css'],
    changeDetection: ChangeDetectionStrategy.Eager,
    imports: [NgOptimizedImage, RouterLink, RouterLinkActive, RouterOutlet, FormsModule, QuantityPickerComponent, PriceTagComponent, ReviewSummaryComponent]
})
export class BookDetailComponent {
  private readonly reviews = inject(ReviewFeedService);
  protected readonly feed = signal(this.reviews.latest());

  @ViewChild(QuantityPickerComponent) picker!: QuantityPickerComponent;
  @Input() isbn = '';
  @Input() book?: Book;

  title = 'Dune';
  author = 'Frank Herbert';
  coverUrl = 'assets/covers/dune.svg';
  inStock = true;
  price = 450;
  inCart = signal(0);
  total = computed(() => this.inCart() * this.price);
  rating = 90;
  coupon = '';
  giftNote = '';
  amount = signal(1);

  constructor() {
    effect(() => console.log('Copies in cart:', this.inCart()));
  }

  protected retry(reset: () => void): void {
    this.feed.set(this.reviews.latest());
    reset();
  }

  addToCart(): void {
    this.inCart.update(c => c + 1);
  }

  onGiftNoteInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.giftNote = input.value;
  }

  applyCoupon(code: string): void {
    this.coupon = code;
  }

  resetQuantity(): void {
    this.picker.reset();
  }
}
