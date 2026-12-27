import { Component, linkedSignal, signal } from '@angular/core';
import { QuantityStepperComponent } from '../quantity-stepper/quantity-stepper.component';

const COPIES_PER_BOX = 20;

@Component({
  selector: 'app-bulk-order',
  imports: [QuantityStepperComponent],
  template: `
    <h2>Bulk order</h2>
    <app-quantity-stepper label="Copies" [(value)]="copies" [min]="1" />
    <app-quantity-stepper label="Boxes" [(value)]="boxes" [min]="1" />
    <p>{{ copies() }} copies in {{ boxes() }} boxes</p>
  `
})
export class BulkOrderComponent {
  protected readonly copies = signal(20);

  // boxes is derived from copies; writing to it writes to copies
  protected readonly boxes = linkedSignal(() => Math.ceil(this.copies() / COPIES_PER_BOX), {
    set: (boxes) => this.copies.set(boxes * COPIES_PER_BOX)
  });
}
