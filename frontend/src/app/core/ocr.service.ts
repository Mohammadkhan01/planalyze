import { Injectable, inject } from '@angular/core';
import { I18n } from './i18n.service';
import { today } from './format';
import { ReceiptFields, parseReceipt } from './receipt-parser';

export interface ReceiptReading extends ReceiptFields {
  text: string;
  confidence: number;
}

/**
 * Reads a photographed bill on the phone itself, so the picture never leaves the device for this step. The engine and its
 * English and Bangla language data are shipped with the app and only downloaded the first time someone asks to read a bill.
 */
@Injectable({ providedIn: 'root' })
export class ReceiptReader {
  private readonly i18n = inject(I18n);

  async read(file: File): Promise<ReceiptReading> {
    const { createWorker } = await import('tesseract.js');
    const languages = this.i18n.lang() === 'bn' ? ['eng', 'ben'] : ['eng'];
    const worker = await createWorker(languages, 1, {
      workerPath: '/ocr/worker.min.js',
      corePath: '/ocr/core',
      langPath: '/ocr/lang',
      gzip: true,
    });
    try {
      const { data } = await worker.recognize(file);
      return { ...parseReceipt(data.text, today()), text: data.text, confidence: data.confidence };
    } finally {
      await worker.terminate();
    }
  }
}
